using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Data;

public static class AdminSeeder
{
    public static void Seed(Database db)
    {
        const string sql = @"
IF NOT EXISTS (SELECT 1 FROM Administrator)
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    INSERT INTO User_Account (username, email, password_hash, account_status)
    VALUES (@username, @email, @hash, 'Active');

    INSERT INTO Administrator (user_id, full_name)
    VALUES (SCOPE_IDENTITY(), @fullName);

    COMMIT;
END";

        db.Execute(sql,
            new SqlParameter("@username", "admin"),
            new SqlParameter("@email", "admin@foodwaste.local"),
            new SqlParameter("@hash", PasswordHasher.Hash("Admin@123")),
            new SqlParameter("@fullName", "System Administrator"));
    }
}