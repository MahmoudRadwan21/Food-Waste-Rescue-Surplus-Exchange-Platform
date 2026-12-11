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

/* ============================================================
   P-RPT-1  Impact report: requests received and accepted
   Used by: Provider impact report (/Provider/Reports)
   Period = the current month and the months before it (@months in total).
   The previous period has the same length and ends where this one starts.
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));
DECLARE @prev DATE = DATEADD(MONTH, -@months, @from);

SELECT ISNULL(SUM(CASE WHEN r.request_date >= @from THEN 1 ELSE 0 END), 0) AS requests_received,
       ISNULL(SUM(CASE WHEN r.request_date >= @from AND r.request_status = 'Accepted' THEN 1 ELSE 0 END), 0) AS requests_accepted,
       ISNULL(SUM(CASE WHEN r.request_date < @from THEN 1 ELSE 0 END), 0) AS previous_period_received
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE l.provider_id = @pid AND r.request_date >= @prev;

/* ============================================================
   P-RPT-2  Impact report: median time to accept a request
   Used by: Provider impact report (/Provider/Reports)
   Time to accept = first 'Accepted' row in Request_Status_Log minus request_date.
   The median is used because one slow request would distort an average.
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));

SELECT TOP 1 PERCENTILE_CONT(0.5) WITHIN GROUP (ORDER BY t.secs) OVER () AS median_seconds_to_accept
FROM (SELECT CAST(DATEDIFF(SECOND, r.request_date, d.decided_at) AS FLOAT) AS secs
      FROM Collection_Request r
      JOIN Food_Listing l ON l.listing_id = r.listing_id
      CROSS APPLY (SELECT MIN(g.changed_at) AS decided_at
                   FROM Request_Status_Log g
                   WHERE g.request_id = r.request_id AND g.new_status = 'Accepted') d
      WHERE l.provider_id = @pid AND r.request_status = 'Accepted'
        AND r.request_date >= @from AND d.decided_at IS NOT NULL) t;

/* ============================================================
   P-RPT-3  Impact report: collections completed, average rating, kg collected
   Used by: Provider impact report (/Provider/Reports)
   Only kg is summed, because other units cannot be added to it.
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));
DECLARE @prev DATE = DATEADD(MONTH, -@months, @from);

SELECT COUNT(DISTINCT CASE WHEN c.scheduled_time >= @from THEN c.collection_id END) AS collections_completed,
       COUNT(DISTINCT CASE WHEN c.scheduled_time < @from THEN c.collection_id END) AS previous_period_completed,
       AVG(CASE WHEN c.scheduled_time >= @from THEN CAST(f.rating AS FLOAT) END) AS avg_rating,
       COUNT(CASE WHEN c.scheduled_time >= @from THEN f.feedback_id END) AS rating_count
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
LEFT JOIN Collection_Feedback f ON f.collection_id = c.collection_id
WHERE l.provider_id = @pid AND c.collection_status = 'Completed' AND c.scheduled_time >= @prev;

SELECT ISNULL(SUM(CASE WHEN c.scheduled_time >= @from THEN i.quantity ELSE 0 END), 0) AS kg_collected,
       ISNULL(SUM(CASE WHEN c.scheduled_time < @from THEN i.quantity ELSE 0 END), 0) AS previous_period_kg
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
WHERE l.provider_id = @pid AND c.collection_status = 'Completed'
  AND i.unit = 'kg' AND c.scheduled_time >= @prev;

/* ============================================================
   P-RPT-4  Impact report: month by month
   Used by: Provider impact report (/Provider/Reports) and its CSV download
   Requests are counted by request_date, completed collections by scheduled_time.
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;

WITH m AS (
    SELECT DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1) AS month_start, 1 AS n
    UNION ALL
    SELECT DATEADD(MONTH, -1, month_start), n + 1 FROM m WHERE n < @months
)
SELECT m.month_start,
       (SELECT COUNT(*)
        FROM Collection_Request r
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        WHERE l.provider_id = @pid
          AND r.request_date >= m.month_start
          AND r.request_date < DATEADD(MONTH, 1, m.month_start)) AS requests_received,
       (SELECT COUNT(*)
        FROM Scheduled_Collection c
        JOIN Collection_Request r ON r.request_id = c.request_id
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        WHERE l.provider_id = @pid AND c.collection_status = 'Completed'
          AND c.scheduled_time >= m.month_start
          AND c.scheduled_time < DATEADD(MONTH, 1, m.month_start)) AS collections_completed,
       (SELECT ISNULL(SUM(i.quantity), 0)
        FROM Scheduled_Collection c
        JOIN Collection_Request r ON r.request_id = c.request_id
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
        WHERE l.provider_id = @pid AND c.collection_status = 'Completed' AND i.unit = 'kg'
          AND c.scheduled_time >= m.month_start
          AND c.scheduled_time < DATEADD(MONTH, 1, m.month_start)) AS kg_collected
FROM m
ORDER BY m.month_start DESC;

/* ============================================================
   P-RPT-5  Impact report: organizations served
   Used by: Provider impact report (/Provider/Reports)
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));

SELECT TOP 5 o.organization_name, COUNT(*) AS collections_completed
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE l.provider_id = @pid AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY o.user_id, o.organization_name
ORDER BY collections_completed DESC, o.organization_name;

/* ============================================================
   P-RPT-6  Impact report: food collected by category and unit
   Used by: Provider impact report (/Provider/Reports)
   Units are kept apart because kg, piece, box, liter and meal cannot be added.
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));

SELECT ISNULL(cat.category_name, N'Uncategorised') AS category, i.unit, SUM(i.quantity) AS total_quantity
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
LEFT JOIN Food_Category cat ON cat.category_id = i.category_id
WHERE l.provider_id = @pid AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY ISNULL(cat.category_name, N'Uncategorised'), i.unit
ORDER BY category, i.unit;
/* ============================================================
   P-RPT-7  Impact report: rescue funnel
   Used by: Provider impact report (/Provider/Reports)
   Listings posted in the period and how far each one got.
   Expired unclaimed = expired, or past expiry while still Available, with no accepted request.
   Missed pickups are counted by pickup date.
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));
SELECT COUNT(*) AS listed,
       ISNULL(SUM(x.requested), 0) AS requested,
       ISNULL(SUM(x.accepted), 0) AS accepted,
       ISNULL(SUM(x.collected), 0) AS collected,
       ISNULL(SUM(x.expired_unclaimed), 0) AS expired_unclaimed,
       (SELECT COUNT(*)
        FROM Scheduled_Collection c
        JOIN Collection_Request r ON r.request_id = c.request_id
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        WHERE l.provider_id = @pid AND c.collection_status = 'Missed' AND c.scheduled_time >= @from) AS missed_pickups
FROM (SELECT CASE WHEN EXISTS (SELECT 1 FROM Collection_Request r WHERE r.listing_id = l.listing_id)
                  THEN 1 ELSE 0 END AS requested,
             CASE WHEN EXISTS (SELECT 1 FROM Collection_Request r
                               WHERE r.listing_id = l.listing_id AND r.request_status = 'Accepted')
                  THEN 1 ELSE 0 END AS accepted,
             CASE WHEN EXISTS (SELECT 1 FROM Collection_Request r
                               JOIN Scheduled_Collection c ON c.request_id = r.request_id
                               WHERE r.listing_id = l.listing_id AND c.collection_status = 'Completed')
                  THEN 1 ELSE 0 END AS collected,
             CASE WHEN (l.listing_status = 'Expired' OR (l.listing_status = 'Available' AND l.expiry_date < SYSDATETIME()))
                       AND NOT EXISTS (SELECT 1 FROM Collection_Request r
                                       WHERE r.listing_id = l.listing_id AND r.request_status = 'Accepted')
                  THEN 1 ELSE 0 END AS expired_unclaimed
      FROM Food_Listing l
      WHERE l.provider_id = @pid AND l.created_at >= @from AND l.listing_status <> 'Removed') x;
/* ============================================================
   P-RPT-8  Impact report: ratings by number of stars
   Used by: Provider impact report (/Provider/Reports)
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));
SELECT CAST(f.rating AS INT) AS stars, COUNT(*) AS ratings
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE l.provider_id = @pid AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY CAST(f.rating AS INT)
ORDER BY stars DESC;
/* ============================================================
   P-RPT-9  Impact report: latest recipient comments
   Used by: Provider impact report (/Provider/Reports)
   ============================================================ */
DECLARE @pid INT = 2;
DECLARE @months INT = 6;
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));
SELECT TOP 3 o.organization_name, CAST(f.rating AS INT) AS rating, f.comment, f.feedback_date
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE l.provider_id = @pid AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
  AND f.comment IS NOT NULL AND LEN(f.comment) > 0
ORDER BY f.feedback_date DESC, f.feedback_id DESC;