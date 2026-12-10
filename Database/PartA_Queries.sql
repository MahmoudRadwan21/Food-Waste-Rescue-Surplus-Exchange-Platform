USE FoodWasteRescue;
GO

SELECT COUNT(*) AS active_providers
FROM Food_Provider p
JOIN User_Account u ON u.user_id = p.user_id
WHERE u.account_status = 'Active';

SELECT COUNT(*) AS active_recipients
FROM Recipient_Organization r
JOIN User_Account u ON u.user_id = r.user_id
WHERE u.account_status = 'Active';

SELECT COUNT(*) AS available_listings
FROM Food_Listing
WHERE listing_status = 'Available';
GO

DECLARE @id NVARCHAR(120) = 'provider1';

SELECT u.user_id, u.username, u.password_hash, u.account_status,
       CASE WHEN a.user_id IS NOT NULL THEN 'Administrator'
            WHEN p.user_id IS NOT NULL THEN 'Provider'
            WHEN r.user_id IS NOT NULL THEN 'Recipient'
       END AS role
FROM User_Account u
LEFT JOIN Administrator a ON a.user_id = u.user_id
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization r ON r.user_id = u.user_id
WHERE u.username = @id OR u.email = @id;
GO

DECLARE @username NVARCHAR(50) = 'newbakery';
DECLARE @email NVARCHAR(120) = 'newbakery@example.com';
DECLARE @license VARCHAR(60) = 'LIC-100';
DECLARE @registration VARCHAR(60) = 'REG-100';

SELECT COUNT(*) AS username_taken FROM User_Account WHERE username = @username;
SELECT COUNT(*) AS email_taken FROM User_Account WHERE email = @email;
SELECT COUNT(*) AS license_taken FROM Food_Provider WHERE license_number = @license;
SELECT COUNT(*) AS registration_taken FROM Recipient_Organization WHERE registration_number = @registration;
GO

DECLARE @username NVARCHAR(50) = 'newbakery';
DECLARE @email NVARCHAR(120) = 'newbakery@example.com';
DECLARE @hash VARCHAR(128) = '100000.c2FtcGxlU2FsdA==.c2FtcGxlSGFzaA==';
DECLARE @phone VARCHAR(25) = '01000000000';
DECLARE @name NVARCHAR(100) = 'New Bakery';
DECLARE @type VARCHAR(20) = 'Bakery';
DECLARE @number VARCHAR(60) = 'LIC-100';
DECLARE @extra NVARCHAR(500) = 'Fresh bread every morning';

SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO User_Account (username, email, password_hash, account_status, phone)
VALUES (@username, @email, @hash, 'Pending', @phone);
INSERT INTO Food_Provider (user_id, business_name, business_type, license_number, description)
VALUES (SCOPE_IDENTITY(), @name, @type, @number, @extra);
ROLLBACK;
GO

DECLARE @username NVARCHAR(50) = 'newcharity';
DECLARE @email NVARCHAR(120) = 'newcharity@example.com';
DECLARE @hash VARCHAR(128) = '100000.c2FtcGxlU2FsdA==.c2FtcGxlSGFzaA==';
DECLARE @phone VARCHAR(25) = '01000000001';
DECLARE @name NVARCHAR(120) = 'New Charity';
DECLARE @number VARCHAR(60) = 'REG-100';
DECLARE @type VARCHAR(30) = 'Charity';
DECLARE @contact NVARCHAR(100) = 'Sara Ali';
DECLARE @extra NVARCHAR(500) = 'Serves 200 meals per day';

SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO User_Account (username, email, password_hash, account_status, phone)
VALUES (@username, @email, @hash, 'Pending', @phone);
INSERT INTO Recipient_Organization (user_id, organization_name, registration_number, organization_type, contact_person, capacity_description)
VALUES (SCOPE_IDENTITY(), @name, @number, @type, @contact, @extra);
ROLLBACK;
GO

DECLARE @id INT = 4;

SELECT u.username, u.email, u.phone, u.account_status, u.created_at,
       COALESCE(a.full_name, p.business_name, r.organization_name) AS display_name
FROM User_Account u
LEFT JOIN Administrator a ON a.user_id = u.user_id
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization r ON r.user_id = u.user_id
WHERE u.user_id = @id;
GO

DECLARE @id INT = 4;
DECLARE @email NVARCHAR(120) = 'provider1@foodwaste.local';
DECLARE @phone VARCHAR(25) = '01012345678';

SELECT COUNT(*) AS email_used_by_another
FROM User_Account
WHERE email = @email AND user_id <> @id;

BEGIN TRANSACTION;
UPDATE User_Account
SET email = @email, phone = @phone
WHERE user_id = @id;
ROLLBACK;
GO

DECLARE @id INT = 4;
DECLARE @hash VARCHAR(128) = '100000.c2FtcGxlU2FsdA==.c2FtcGxlSGFzaA==';

SELECT password_hash FROM User_Account WHERE user_id = @id;

BEGIN TRANSACTION;
UPDATE User_Account SET password_hash = @hash WHERE user_id = @id;
ROLLBACK;
GO

DECLARE @username NVARCHAR(50) = 'admin';
DECLARE @email NVARCHAR(120) = 'admin@foodwaste.local';
DECLARE @hash VARCHAR(128) = '100000.c2FtcGxlU2FsdA==.c2FtcGxlSGFzaA==';
DECLARE @fullName NVARCHAR(100) = 'System Administrator';

IF NOT EXISTS (SELECT 1 FROM Administrator)
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    INSERT INTO User_Account (username, email, password_hash, account_status)
    VALUES (@username, @email, @hash, 'Active');

    INSERT INTO Administrator (user_id, full_name)
    VALUES (SCOPE_IDENTITY(), @fullName);

    ROLLBACK;
END
GO

DECLARE @hash VARCHAR(128) = '100000.c2FtcGxlU2FsdA==.c2FtcGxlSGFzaA==';

IF NOT EXISTS (SELECT 1 FROM User_Account WHERE username = 'provider1')
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    INSERT INTO User_Account (username, email, password_hash, account_status, decision, decision_date, approved_by)
    VALUES ('provider1', 'provider1@foodwaste.local', @hash, 'Active', 'Approved', SYSDATETIME(),
            (SELECT TOP 1 user_id FROM Administrator ORDER BY user_id));

    INSERT INTO Food_Provider (user_id, business_name, business_type, license_number, description)
    VALUES (SCOPE_IDENTITY(), 'Demo Bakery', 'Bakery', 'DEMO-LIC-001', 'Demo provider account for development');

    ROLLBACK;
END
GO
DECLARE @hash VARCHAR(128) = '100000.c2FtcGxlU2FsdA==.c2FtcGxlSGFzaA==';

IF NOT EXISTS (SELECT 1 FROM User_Account WHERE username = 'recipient1')
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    INSERT INTO User_Account (username, email, password_hash, account_status, decision, decision_date, approved_by)
    VALUES ('recipient1', 'recipient1@foodwaste.local', @hash, 'Active', 'Approved', SYSDATETIME(),
            (SELECT TOP 1 user_id FROM Administrator ORDER BY user_id));

    INSERT INTO Recipient_Organization (user_id, organization_name, registration_number, organization_type, contact_person, capacity_description)
    VALUES (SCOPE_IDENTITY(), 'Demo Food Bank', 'DEMO-REG-001', 'Food Bank', 'Demo Contact', 'Demo recipient account for development');

    ROLLBACK;
END
GO

DECLARE @username NVARCHAR(50) = 'admin3';
DECLARE @email NVARCHAR(120) = 'admin3@foodwaste.local';
DECLARE @hash VARCHAR(128) = '100000.c2FtcGxlU2FsdA==.c2FtcGxlSGFzaA==';
DECLARE @phone VARCHAR(25) = '01000000002';
DECLARE @fullName NVARCHAR(100) = 'Third Administrator';
DECLARE @creator INT = 1;

SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO User_Account (username, email, password_hash, account_status, phone, decision, decision_date, approved_by)
VALUES (@username, @email, @hash, 'Active', @phone, 'Approved', SYSDATETIME(), @creator);
INSERT INTO Administrator (user_id, full_name, created_by)
VALUES (SCOPE_IDENTITY(), @fullName, @creator);
ROLLBACK;
GO