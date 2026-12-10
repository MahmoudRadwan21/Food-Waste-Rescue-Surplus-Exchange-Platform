USE FoodWasteRescue;
GO
-- ===== Provider: Categories =====

-- List categories with how many listing items use each one
SELECT c.category_id, c.category_name, c.description, COUNT(i.item_no) AS item_count
FROM Food_Category c
LEFT JOIN Listing_Food_Item i ON i.category_id = c.category_id
GROUP BY c.category_id, c.category_name, c.description
ORDER BY c.category_name;
GO
-- Duplicate-name check (used for add and edit; @id = 0 when adding)
DECLARE @name NVARCHAR(80) = N'Bakery';
DECLARE @id INT = 0;
SELECT COUNT(*) AS name_taken
FROM Food_Category
WHERE category_name = @name AND category_id <> @id;
GO
-- Add category
DECLARE @name NVARCHAR(80) = N'Sample category';
DECLARE @desc NVARCHAR(255) = N'Sample description';
BEGIN TRANSACTION;
INSERT INTO Food_Category (category_name, description) VALUES (@name, @desc);
ROLLBACK;
GO
-- Edit category
DECLARE @id INT = 1;
DECLARE @name NVARCHAR(80) = N'Bakery';
DECLARE @desc NVARCHAR(255) = N'Bread, pastries and baked goods';
BEGIN TRANSACTION;
UPDATE Food_Category SET category_name = @name, description = @desc WHERE category_id = @id;
ROLLBACK;
GO
-- Delete category (only allowed when no listing item uses it)
DECLARE @id INT = 10;
SELECT COUNT(*) AS items_using_category FROM Listing_Food_Item WHERE category_id = @id;
BEGIN TRANSACTION;
DELETE FROM Food_Category WHERE category_id = @id;
ROLLBACK;
GO

-- =====================================================================
-- Provider: Pickup Locations   (@provider_id = the logged-in provider's user_id)
-- =====================================================================

-- P-LOC-1: my locations with the number of listings using each one
DECLARE @provider_id INT = 2;   -- example value
SELECT l.location_id, l.location_name, l.street, l.area, l.city, l.access_notes,
       COUNT(f.listing_id) AS listing_count
FROM Pickup_Location l
LEFT JOIN Food_Listing f ON f.location_id = l.location_id
WHERE l.provider_id = @provider_id
GROUP BY l.location_id, l.location_name, l.street, l.area, l.city, l.access_notes
ORDER BY l.location_name;

-- P-LOC-2: duplicate-name check for the same provider (on edit, exclude the row itself)
SELECT COUNT(*) FROM Pickup_Location
WHERE provider_id = @provider_id AND location_name = N'Main Kitchen' AND location_id <> 0;

-- P-LOC-3: add a location
BEGIN TRANSACTION;
INSERT INTO Pickup_Location (location_name, street, area, city, access_notes, provider_id)
VALUES (N'Test Location', N'1 Test Street', N'Test Area', N'Cairo', NULL, @provider_id);
SELECT * FROM Pickup_Location WHERE provider_id = @provider_id;
ROLLBACK;

-- P-LOC-4: edit a location (only if it belongs to the provider)
BEGIN TRANSACTION;
UPDATE Pickup_Location
SET location_name = N'Renamed', street = N'2 Test Street', area = N'Area', city = N'Giza', access_notes = N'Back door'
WHERE location_id = 1 AND provider_id = @provider_id;
ROLLBACK;

-- P-LOC-5: can the location be deleted? (only if no listing uses it)
SELECT COUNT(*) FROM Food_Listing f
JOIN Pickup_Location l ON l.location_id = f.location_id
WHERE f.location_id = 1 AND l.provider_id = @provider_id;

-- P-LOC-6: delete a location (only if it belongs to the provider and is unused)
BEGIN TRANSACTION;
DELETE FROM Pickup_Location WHERE location_id = 1 AND provider_id = @provider_id;
ROLLBACK;
