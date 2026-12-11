-- Development test data for the Provider pages (safe to run more than once).
SET NOCOUNT ON;
DECLARE @pid INT = 2;   -- provider1
IF NOT EXISTS (SELECT 1 FROM Food_Provider WHERE user_id = @pid)
    THROW 50001, 'Provider with user_id 2 was not found.', 1;

IF NOT EXISTS (SELECT 1 FROM Pickup_Location WHERE provider_id = @pid AND location_name = N'Main Kitchen')
    INSERT INTO Pickup_Location (location_name, street, area, city, access_notes, provider_id)
    VALUES (N'Main Kitchen', N'12 Nile Street', N'Maadi', N'Cairo', NULL, @pid);

DECLARE @loc INT = (SELECT location_id FROM Pickup_Location WHERE provider_id = @pid AND location_name = N'Main Kitchen');

INSERT INTO Food_Listing (title, description, listing_status, pickup_window_start, pickup_window_end, expiry_date, storage_conditions, created_at, provider_id, location_id)
SELECT v.title, v.descr, v.st, v.ws, v.we, v.ex, v.sc, SYSDATETIME(), @pid, @loc
FROM (VALUES
    (N'[Test] Fresh bread',   N'Baked this morning',        'Available', DATEADD(HOUR, 2, SYSDATETIME()),  DATEADD(HOUR, 6, SYSDATETIME()),  DATEADD(DAY, 1, SYSDATETIME()),  'Room temperature'),
    (N'[Test] Cooked rice',   N'Rice and vegetables',       'Available', DATEADD(HOUR, 3, SYSDATETIME()),  DATEADD(HOUR, 8, SYSDATETIME()),  DATEADD(DAY, 1, SYSDATETIME()),  'Refrigerated'),
    (N'[Test] Old yoghurt',   N'Past its expiry date',      'Available', DATEADD(DAY, -2, SYSDATETIME()),  DATEADD(HOUR, -46, SYSDATETIME()), DATEADD(DAY, -1, SYSDATETIME()), 'Refrigerated'),
    (N'[Test] Expired juice', N'Marked as expired',         'Expired',   DATEADD(DAY, -3, SYSDATETIME()),  DATEADD(HOUR, -70, SYSDATETIME()), DATEADD(DAY, -2, SYSDATETIME()), 'Room temperature')
) AS v(title, descr, st, ws, we, ex, sc)
WHERE NOT EXISTS (SELECT 1 FROM Food_Listing f WHERE f.provider_id = @pid AND f.title = v.title);

INSERT INTO Listing_Food_Item (listing_id, item_no, item_name, quantity, unit, allergen_notes, category_id)
SELECT f.listing_id, 1, v.item, v.qty, v.unit, NULL, c.category_id
FROM (VALUES
    (N'[Test] Fresh bread',   N'Baladi bread',   20, 'piece', N'Bakery'),
    (N'[Test] Cooked rice',   N'Rice with veg',   5, 'kg',    N'Prepared Meals'),
    (N'[Test] Old yoghurt',   N'Plain yoghurt',  12, 'box',   N'Dairy'),
    (N'[Test] Expired juice', N'Orange juice',    8, 'liter', N'Beverages')
) AS v(title, item, qty, unit, cat)
JOIN Food_Listing f ON f.provider_id = @pid AND f.title = v.title
JOIN Food_Category c ON c.category_name = v.cat
WHERE NOT EXISTS (SELECT 1 FROM Listing_Food_Item i WHERE i.listing_id = f.listing_id);

SELECT f.listing_id, f.title, f.listing_status, COUNT(i.item_no) AS items
FROM Food_Listing f LEFT JOIN Listing_Food_Item i ON i.listing_id = f.listing_id
WHERE f.provider_id = @pid GROUP BY f.listing_id, f.title, f.listing_status;
