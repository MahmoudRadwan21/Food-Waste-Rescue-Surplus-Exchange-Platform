using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Data;

public class OtpService
{
    private const int ValidMinutes = 5;

    private readonly Database _db;
    private readonly IConfiguration _config;
    private readonly ILogger<OtpService> _log;

    public OtpService(Database db, IConfiguration config, ILogger<OtpService> log)
    {
        _db = db;
        _config = config;
        _log = log;
    }

    public void Issue(int userId)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6");

        _db.Execute(
            @"UPDATE User_Account
              SET otp_code = @code,
                  otp_expiry = DATEADD(MINUTE, @minutes, SYSDATETIME()),
                  is_2fa_verified = 0
              WHERE user_id = @id",
            new SqlParameter("@code", Hash(code)),
            new SqlParameter("@minutes", ValidMinutes),
            new SqlParameter("@id", userId));

        var email = _db.Scalar<string>("SELECT email FROM User_Account WHERE user_id = @id",
            new SqlParameter("@id", userId)) ?? "";

        Deliver(email, code);
    }

    public bool Verify(int userId, string code)
    {
        var row = _db.Query(
            @"SELECT otp_code,
                     CASE WHEN otp_expiry >= SYSDATETIME() THEN 1 ELSE 0 END
              FROM User_Account
              WHERE user_id = @id",
            r => new { Hash = r.IsDBNull(0) ? null : r.GetString(0), Valid = r.GetInt32(1) == 1 },
            new SqlParameter("@id", userId)).FirstOrDefault();

        if (row is null || row.Hash is null || !row.Valid)
            return false;

        var expected = Encoding.UTF8.GetBytes(row.Hash);
        var actual = Encoding.UTF8.GetBytes(Hash(code.Trim()));
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            return false;

        _db.Execute(
            @"UPDATE User_Account
              SET otp_code = NULL, otp_expiry = NULL, is_2fa_verified = 1
              WHERE user_id = @id",
            new SqlParameter("@id", userId));
        return true;
    }

    public void Clear(int userId)
    {
        _db.Execute(
            @"UPDATE User_Account
              SET otp_code = NULL, otp_expiry = NULL, is_2fa_verified = 0
              WHERE user_id = @id",
            new SqlParameter("@id", userId));
    }

    private static string Hash(string code)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
    }

    private void Deliver(string email, string code)
    {
        var host = _config["Smtp:Host"];

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(email))
        {
            _log.LogWarning("Admin verification code for {Email}: {Code}", email, code);
            return;
        }

        try
        {
            var from = _config["Smtp:From"] ?? _config["Smtp:User"] ?? "no-reply@foodwaste.local";
            using var client = new SmtpClient(host, int.TryParse(_config["Smtp:Port"], out var port) ? port : 587)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(_config["Smtp:User"], _config["Smtp:Password"])
            };
            using var message = new MailMessage(from, email)
            {
                Subject = "Your Food Waste Rescue verification code",
                Body = $"Your verification code is {code}. It expires in {ValidMinutes} minutes."
            };
            client.Send(message);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Could not send the verification email.");
            _log.LogWarning("Admin verification code for {Email}: {Code}", email, code);
        }
    }
}