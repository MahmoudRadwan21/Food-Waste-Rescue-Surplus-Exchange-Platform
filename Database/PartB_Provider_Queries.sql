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
