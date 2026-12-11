USE FoodWasteRescue;
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @p1 INT = (SELECT u.user_id FROM User_Account u JOIN Food_Provider p ON p.user_id = u.user_id WHERE u.username = 'provider1');
DECLARE @p2 INT = (SELECT u.user_id FROM User_Account u JOIN Food_Provider p ON p.user_id = u.user_id WHERE u.username = 'mahmoudradwan');
DECLARE @r1 INT = (SELECT u.user_id FROM User_Account u JOIN Recipient_Organization o ON o.user_id = u.user_id WHERE u.username = 'recipient1');
DECLARE @r2 INT = (SELECT u.user_id FROM User_Account u JOIN Recipient_Organization o ON o.user_id = u.user_id WHERE u.username = 'AlKhair');

IF @p1 IS NULL OR @p2 IS NULL OR @r1 IS NULL OR @r2 IS NULL
BEGIN
    ROLLBACK;
    PRINT 'One of the demo accounts was not found. Nothing was inserted.';
    RETURN;
END

INSERT INTO Food_Category (category_name, description)
SELECT v.n, v.d
FROM (VALUES
    (N'Bakery', N'Bread, pastries and cakes'),
    (N'Prepared meals', N'Cooked meals ready to serve'),
    (N'Fresh produce', N'Fruit and vegetables'),
    (N'Dairy', N'Milk, cheese and yogurt'),
    (N'Frozen food', N'Food stored frozen')
) AS v(n, d)
WHERE NOT EXISTS (SELECT 1 FROM Food_Category c WHERE c.category_name = v.n);

INSERT INTO Pickup_Location (location_name, street, area, city, access_notes, provider_id)
SELECT v.name, v.street, v.area, v.city, v.notes, v.pid
FROM (VALUES
    (N'Demo Bakery - Dokki', N'12 Tahrir Street', N'Dokki', N'Giza', N'Ring the bell at the side door', @p1),
    (N'Demo Bakery - Downtown', N'5 Talaat Harb Street', N'Downtown', N'Cairo', N'Ask for the manager', @p1),
    (N'Main Kitchen - Maadi', N'8 Corniche El Nil', N'Maadi', N'Cairo', N'Back entrance, ground floor', @p2)
) AS v(name, street, area, city, notes, pid)
WHERE NOT EXISTS (SELECT 1 FROM Pickup_Location l WHERE l.location_name = v.name AND l.provider_id = v.pid);

INSERT INTO Food_Listing (title, description, listing_status, pickup_window_start, pickup_window_end, expiry_date,
                          storage_conditions, created_at, provider_id, location_id)
SELECT v.title, v.descr, v.st,
       DATEADD(HOUR, v.s_off, SYSDATETIME()),
       DATEADD(HOUR, v.e_off, SYSDATETIME()),
       DATEADD(HOUR, v.x_off, SYSDATETIME()),
       v.storage,
       DATEADD(HOUR, v.s_off - 2, SYSDATETIME()),
       v.pid, loc.location_id
FROM (VALUES
    (N'Fresh bread surplus', N'Loaves left from todays baking', 'Available', -1, 48, 72, 'Room temperature', @p1, N'Demo Bakery - Dokki'),
    (N'Pastry assortment', N'Mixed sweet and savory pastries', 'Available', 1, 60, 72, 'Room temperature', @p1, N'Demo Bakery - Downtown'),
    (N'Sandwich boxes', N'Packed sandwiches for lunch', 'Reserved', -1, 24, 48, 'Refrigerated', @p1, N'Demo Bakery - Dokki'),
    (N'Croissants from yesterday', N'Butter croissants, still fresh', 'Collected', -50, -44, -24, 'Room temperature', @p1, N'Demo Bakery - Dokki'),
    (N'Cake slices', N'Assorted cake slices', 'Expired', -75, -70, -48, 'Refrigerated', @p1, N'Demo Bakery - Downtown'),
    (N'Cooked rice trays', N'Rice with vegetables, 3 trays', 'Available', 1, 48, 60, 'Refrigerated', @p2, N'Main Kitchen - Maadi'),
    (N'Vegetable soup', N'Large pot of vegetable soup', 'Available', 2, 48, 60, 'Refrigerated', @p2, N'Main Kitchen - Maadi'),
    (N'Frozen chicken meals', N'Individually packed meals', 'Available', 0, 72, 96, 'Frozen', @p2, N'Main Kitchen - Maadi')
) AS v(title, descr, st, s_off, e_off, x_off, storage, pid, loc_name)
JOIN Pickup_Location loc ON loc.location_name = v.loc_name AND loc.provider_id = v.pid
WHERE NOT EXISTS (SELECT 1 FROM Food_Listing f WHERE f.title = v.title AND f.provider_id = v.pid);

INSERT INTO Listing_Food_Item (listing_id, item_no, item_name, quantity, unit, allergen_notes, category_id)
SELECT f.listing_id, v.n, v.item, v.qty, v.unit, v.allergen, c.category_id
FROM (VALUES
    (N'Fresh bread surplus', 1, N'Baladi bread', 40, 'piece', N'Contains gluten', N'Bakery'),
    (N'Pastry assortment', 1, N'Cheese pastries', 20, 'piece', N'Contains gluten and dairy', N'Bakery'),
    (N'Pastry assortment', 2, N'Sweet pastries', 15, 'piece', N'Contains gluten, eggs and nuts', N'Bakery'),
    (N'Sandwich boxes', 1, N'Chicken sandwich boxes', 12, 'box', N'Contains gluten', N'Prepared meals'),
    (N'Croissants from yesterday', 1, N'Butter croissants', 30, 'piece', N'Contains gluten and dairy', N'Bakery'),
    (N'Cake slices', 1, N'Chocolate cake slices', 18, 'piece', N'Contains gluten, eggs and dairy', N'Bakery'),
    (N'Cooked rice trays', 1, N'Rice with vegetables', 25, 'meal', NULL, N'Prepared meals'),
    (N'Vegetable soup', 1, N'Vegetable soup', 10, 'liter', NULL, N'Prepared meals'),
    (N'Frozen chicken meals', 1, N'Frozen chicken meals', 30, 'meal', NULL, N'Frozen food')
) AS v(title, n, item, qty, unit, allergen, cat)
JOIN Food_Listing f ON f.title = v.title
JOIN Food_Category c ON c.category_name = v.cat
WHERE NOT EXISTS (SELECT 1 FROM Listing_Food_Item i WHERE i.listing_id = f.listing_id AND i.item_no = v.n);

INSERT INTO Collection_Request (request_date, request_status, message, recipient_id, listing_id)
SELECT DATEADD(HOUR, v.h, SYSDATETIME()), v.st, v.msg, v.rid, f.listing_id
FROM (VALUES
    (N'Sandwich boxes', -3, 'Accepted', N'We can collect at 5 PM', @r1),
    (N'Croissants from yesterday', -52, 'Accepted', N'Our team will pick them up', @r1),
    (N'Cake slices', -78, 'Accepted', N'We will send a driver', @r2),
    (N'Fresh bread surplus', -1, 'Pending', N'We serve 150 meals today', @r2),
    (N'Pastry assortment', -2, 'Pending', N'Needed for tomorrow breakfast', @r1),
    (N'Pastry assortment', -1, 'Pending', N'Can collect this evening', @r2),
    (N'Cooked rice trays', -4, 'Cancelled', N'Plans changed', @r1),
    (N'Vegetable soup', -5, 'Rejected', N'Please request earlier next time', @r2)
) AS v(title, h, st, msg, rid)
JOIN Food_Listing f ON f.title = v.title
WHERE NOT EXISTS (SELECT 1 FROM Collection_Request r WHERE r.listing_id = f.listing_id AND r.recipient_id = v.rid);

INSERT INTO Scheduled_Collection (scheduled_time, collection_status, provider_confirmed_at, recipient_confirmed_at, request_id)
SELECT DATEADD(HOUR, v.sched, SYSDATETIME()), v.st,
       DATEADD(HOUR, v.ph, SYSDATETIME()), DATEADD(HOUR, v.rh, SYSDATETIME()), r.request_id
FROM (VALUES
    (N'Sandwich boxes', @r1, 'Scheduled', -1, CAST(NULL AS INT), CAST(NULL AS INT)),
    (N'Croissants from yesterday', @r1, 'Completed', -50, -48, -48),
    (N'Cake slices', @r2, 'Missed', -75, CAST(NULL AS INT), CAST(NULL AS INT))
) AS v(title, rid, st, sched, ph, rh)
JOIN Food_Listing f ON f.title = v.title
JOIN Collection_Request r ON r.listing_id = f.listing_id AND r.recipient_id = v.rid AND r.request_status = 'Accepted'
WHERE NOT EXISTS (SELECT 1 FROM Scheduled_Collection s WHERE s.request_id = r.request_id);

COMMIT;

SELECT 'Food_Category' AS tbl, COUNT(*) AS total FROM Food_Category
UNION ALL SELECT 'Pickup_Location', COUNT(*) FROM Pickup_Location
UNION ALL SELECT 'Food_Listing', COUNT(*) FROM Food_Listing
UNION ALL SELECT 'Listing_Food_Item', COUNT(*) FROM Listing_Food_Item
UNION ALL SELECT 'Collection_Request', COUNT(*) FROM Collection_Request
UNION ALL SELECT 'Scheduled_Collection', COUNT(*) FROM Scheduled_Collection;
GO
