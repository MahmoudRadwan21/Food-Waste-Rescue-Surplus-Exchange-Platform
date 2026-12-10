-- Sample data for demo and testing.
-- Prerequisite: run the app once first (it creates the demo account provider1), then run this in SSMS.
-- Safe to run more than once: it skips data that already exists.
USE FoodWasteRescue;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @provider INT = (SELECT user_id FROM User_Account WHERE username = 'provider1');
IF @provider IS NULL
BEGIN
    RAISERROR('provider1 not found. Run the app once first, then run this script.', 16, 1);
    ROLLBACK TRANSACTION;
    RETURN;
END

DECLARE @category INT, @location INT, @listing INT;

IF NOT EXISTS (SELECT 1 FROM Food_Category WHERE category_name = N'Bakery')
    INSERT INTO Food_Category (category_name) VALUES (N'Bakery');
SET @category = (SELECT category_id FROM Food_Category WHERE category_name = N'Bakery');

SET @location = (SELECT TOP 1 location_id FROM Pickup_Location
                 WHERE provider_id = @provider AND location_name = N'Main branch');
IF @location IS NULL
BEGIN
    INSERT INTO Pickup_Location (location_name, street, area, city, provider_id)
    VALUES (N'Main branch', N'1 Test Street', N'Dokki', N'Giza', @provider);
    SET @location = SCOPE_IDENTITY();
END

IF NOT EXISTS (SELECT 1 FROM Food_Listing WHERE title = N'Fresh bread' AND provider_id = @provider)
BEGIN
    INSERT INTO Food_Listing (title, pickup_window_start, pickup_window_end, expiry_date, storage_conditions, provider_id, location_id)
    VALUES (N'Fresh bread', SYSDATETIME(), DATEADD(DAY, 2, SYSDATETIME()), DATEADD(DAY, 3, SYSDATETIME()), 'Room temperature', @provider, @location);
    SET @listing = SCOPE_IDENTITY();
    INSERT INTO Listing_Food_Item (listing_id, item_no, item_name, quantity, unit, allergen_notes, category_id)
    VALUES (@listing, 1, N'Bread loaves', 20, 'piece', N'Gluten', @category);
END

IF NOT EXISTS (SELECT 1 FROM Food_Listing WHERE title = N'Pastry box' AND provider_id = @provider)
BEGIN
    INSERT INTO Food_Listing (title, pickup_window_start, pickup_window_end, expiry_date, storage_conditions, provider_id, location_id)
    VALUES (N'Pastry box', SYSDATETIME(), DATEADD(DAY, 1, SYSDATETIME()), DATEADD(DAY, 2, SYSDATETIME()), 'Refrigerated', @provider, @location);
    SET @listing = SCOPE_IDENTITY();
    INSERT INTO Listing_Food_Item (listing_id, item_no, item_name, quantity, unit, category_id)
    VALUES (@listing, 1, N'Mixed pastries', 3, 'box', @category);
END

COMMIT TRANSACTION;
GO
