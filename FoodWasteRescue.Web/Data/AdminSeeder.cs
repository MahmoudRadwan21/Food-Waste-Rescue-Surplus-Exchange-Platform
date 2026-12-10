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

    public static void SeedDemoAccounts(Database db)
    {
        const string providerSql = @"
IF NOT EXISTS (SELECT 1 FROM User_Account WHERE username = 'provider1')
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    INSERT INTO User_Account (username, email, password_hash, account_status, decision, decision_date, approved_by)
    VALUES ('provider1', 'provider1@foodwaste.local', @hash, 'Active', 'Approved', SYSDATETIME(),
            (SELECT TOP 1 user_id FROM Administrator ORDER BY user_id));

    INSERT INTO Food_Provider (user_id, business_name, business_type, license_number, description)
    VALUES (SCOPE_IDENTITY(), 'Demo Bakery', 'Bakery', 'DEMO-LIC-001', 'Demo provider account for development');

    COMMIT;
END";

        const string recipientSql = @"
IF NOT EXISTS (SELECT 1 FROM User_Account WHERE username = 'recipient1')
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    INSERT INTO User_Account (username, email, password_hash, account_status, decision, decision_date, approved_by)
    VALUES ('recipient1', 'recipient1@foodwaste.local', @hash, 'Active', 'Approved', SYSDATETIME(),
            (SELECT TOP 1 user_id FROM Administrator ORDER BY user_id));

    INSERT INTO Recipient_Organization (user_id, organization_name, registration_number, organization_type, contact_person, capacity_description)
    VALUES (SCOPE_IDENTITY(), 'Demo Food Bank', 'DEMO-REG-001', 'Food Bank', 'Demo Contact', 'Demo recipient account for development');

    COMMIT;
END";

        db.Execute(providerSql, new SqlParameter("@hash", PasswordHasher.Hash("Test@1234")));
        db.Execute(recipientSql, new SqlParameter("@hash", PasswordHasher.Hash("Test@1234")));
    }
}