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

-- =====================================================================
-- Provider: My listings   (@provider_id = the logged-in provider's user_id)
-- =====================================================================

-- P-LST-1: my listings (optional status filter), with location NAME and counts
DECLARE @provider_id INT = 2;        -- example value
DECLARE @status VARCHAR(10) = NULL;  -- NULL = all statuses
SELECT f.listing_id, f.title, l.location_name, f.listing_status,
       f.pickup_window_start, f.pickup_window_end, f.expiry_date,
       (SELECT COUNT(*) FROM Listing_Food_Item i WHERE i.listing_id = f.listing_id) AS item_count,
       (SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id = f.listing_id) AS request_count,
       (SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id = f.listing_id AND r.request_status = 'Pending') AS pending_count,
       CASE WHEN f.listing_status = 'Available' AND f.expiry_date < SYSDATETIME() THEN 1 ELSE 0 END AS past_expiry
FROM Food_Listing f
JOIN Pickup_Location l ON l.location_id = f.location_id
WHERE f.provider_id = @provider_id
  AND (@status IS NULL OR f.listing_status = @status)
ORDER BY f.created_at DESC;

-- P-LST-2: number of my listings per status (filter badges)
SELECT listing_status, COUNT(*) AS listing_count
FROM Food_Listing
WHERE provider_id = @provider_id
GROUP BY listing_status;

-- P-LST-3: delete my listing (only if it has no requests and was not removed by an admin; items cascade)
BEGIN TRANSACTION;
DELETE f
FROM Food_Listing f
WHERE f.listing_id = 1
  AND f.provider_id = @provider_id
  AND f.listing_status <> 'Removed'
  AND NOT EXISTS (SELECT 1 FROM Collection_Request r WHERE r.listing_id = f.listing_id);
ROLLBACK;

/* ============================================================
   P-LST-4  Create a listing with its items (one transaction)
   Used by: Provider/Donations/Create
   The page runs the same statements and COMMITs. Here we ROLLBACK.
   ============================================================ */
BEGIN TRANSACTION;

DECLARE @pid INT = 2;
DECLARE @loc INT = (SELECT TOP 1 location_id FROM Pickup_Location WHERE provider_id = @pid);

INSERT INTO Food_Listing
    (title, description, pickup_window_start, pickup_window_end, expiry_date, storage_conditions, provider_id, location_id)
SELECT 'Sample listing', NULL,
       DATEADD(HOUR, 1, SYSDATETIME()), DATEADD(HOUR, 5, SYSDATETIME()), DATEADD(DAY, 1, SYSDATETIME()),
       'Refrigerated', @pid, location_id
FROM Pickup_Location
WHERE location_id = @loc AND provider_id = @pid;   -- the location must belong to the provider

DECLARE @id INT = SCOPE_IDENTITY();

INSERT INTO Listing_Food_Item (listing_id, item_no, item_name, quantity, unit, allergen_notes, category_id)
VALUES
    (@id, 1, 'Bread', 2.5,  'kg',    NULL, (SELECT category_id FROM Food_Category WHERE category_name = 'Bakery')),
    (@id, 2, 'Milk',  0.75, 'liter', NULL, (SELECT category_id FROM Food_Category WHERE category_name = 'Dairy'));

SELECT f.listing_id, f.title, i.item_no, i.item_name, i.quantity, i.unit
FROM Food_Listing f
JOIN Listing_Food_Item i ON i.listing_id = f.listing_id
WHERE f.listing_id = @id
ORDER BY i.item_no;

ROLLBACK TRANSACTION;

/* ============================================================
   P-LST-5  Edit a listing and replace its items (one transaction)
   Used by: Provider/Donations/Edit
   The UPDATE only touches a listing that belongs to the provider
   and is still Available. The page COMMITs. Here we ROLLBACK.
   ============================================================ */
BEGIN TRANSACTION;

DECLARE @pid INT = 2;
DECLARE @id INT = (SELECT TOP 1 listing_id FROM Food_Listing
                   WHERE provider_id = @pid AND listing_status = 'Available' ORDER BY listing_id);

UPDATE Food_Listing
SET title = title + ' (edited)', storage_conditions = 'Frozen'
WHERE listing_id = @id AND provider_id = @pid AND listing_status = 'Available';

DELETE FROM Listing_Food_Item WHERE listing_id = @id;

INSERT INTO Listing_Food_Item (listing_id, item_no, item_name, quantity, unit, allergen_notes, category_id)
VALUES (@id, 1, 'Replacement item', 3, 'box', NULL, (SELECT category_id FROM Food_Category WHERE category_name = 'Other'));

SELECT f.listing_id, f.title, f.storage_conditions, i.item_no, i.item_name, i.quantity, i.unit
FROM Food_Listing f
JOIN Listing_Food_Item i ON i.listing_id = f.listing_id
WHERE f.listing_id = @id;

ROLLBACK TRANSACTION;

/* ============================================================
   P-LST-6  Listing details: header, items and requests
   Used by: Provider/Donations/Details
   Three read-only queries. The page shows names, never ids.
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @lid INT = (SELECT TOP 1 listing_id FROM Food_Listing WHERE provider_id = @pid ORDER BY listing_id);

SELECT f.title, f.listing_status, f.pickup_window_start, f.pickup_window_end, f.expiry_date,
       f.storage_conditions, l.location_name, l.street, l.area, l.city, a.full_name AS removed_by
FROM Food_Listing f
JOIN Pickup_Location l ON l.location_id = f.location_id
LEFT JOIN Administrator a ON a.user_id = f.removed_by
WHERE f.listing_id = @lid AND f.provider_id = @pid;

SELECT i.item_no, i.item_name, i.quantity, i.unit, c.category_name, i.allergen_notes
FROM Listing_Food_Item i
JOIN Food_Category c ON c.category_id = i.category_id
WHERE i.listing_id = @lid
ORDER BY i.item_no;

SELECT o.organization_name, o.contact_person, r.request_status, r.request_date, r.message,
       sc.scheduled_time, sc.collection_status
FROM Collection_Request r
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
LEFT JOIN Scheduled_Collection sc ON sc.request_id = r.request_id
WHERE r.listing_id = @lid
ORDER BY CASE r.request_status WHEN 'Pending' THEN 0 WHEN 'Accepted' THEN 1 ELSE 2 END,
         r.request_date DESC;

/* ============================================================
   P-DSH-1  Provider dashboard: counts, waiting requests, expiring listings
   Used by: Provider dashboard (/Provider)
   Three read-only queries. Active means Available and not past its expiry.
   Completed collections are counted by the month of the scheduled time.
   ============================================================ */
DECLARE @pid INT = 2;

SELECT
    (SELECT COUNT(*) FROM Food_Listing
     WHERE provider_id = @pid AND listing_status = 'Available' AND expiry_date >= SYSDATETIME()) AS active_listings,
    (SELECT COUNT(*)
     FROM Scheduled_Collection sc
     JOIN Collection_Request r ON r.request_id = sc.request_id
     JOIN Food_Listing f ON f.listing_id = r.listing_id
     WHERE f.provider_id = @pid
       AND sc.collection_status = 'Completed'
       AND sc.scheduled_time >= DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1)
       AND sc.scheduled_time < DATEADD(MONTH, 1, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1))) AS completed_this_month;

SELECT TOP 6 o.organization_name, f.title, r.request_date, r.message, COUNT(*) OVER () AS total_waiting
FROM Collection_Request r
JOIN Food_Listing f ON f.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE f.provider_id = @pid AND r.request_status = 'Pending'
ORDER BY r.request_date, r.request_id;

SELECT TOP 6 f.title, f.expiry_date,
       (SELECT COUNT(*) FROM Collection_Request r
        WHERE r.listing_id = f.listing_id AND r.request_status = 'Pending') AS pending_requests,
       COUNT(*) OVER () AS total_expiring
FROM Food_Listing f
WHERE f.provider_id = @pid
  AND f.listing_status = 'Available'
  AND f.expiry_date >= SYSDATETIME()
  AND f.expiry_date < DATEADD(HOUR, 24, SYSDATETIME())
ORDER BY f.expiry_date, f.listing_id;

/* ============================================================
   P-LST-7  Edit page notice: pending requests on a listing
   Used by: Provider edit listing page (/Provider/Donations/Edit)
   One read-only query. The page shows the count, never ids.
   ============================================================ */
DECLARE @lid INT = 1;

SELECT COUNT(*) AS pending_requests
FROM Collection_Request r
WHERE r.listing_id = @lid
  AND r.request_status = 'Pending';
