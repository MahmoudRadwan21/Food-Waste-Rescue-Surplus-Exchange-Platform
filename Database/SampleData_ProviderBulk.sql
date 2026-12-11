USE FoodWasteRescue;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @today DATETIME2(0) = CAST(CAST(SYSDATETIME() AS DATE) AS DATETIME2(0));
DECLARE @nowh  DATETIME2(0) = DATEADD(HOUR, DATEDIFF(HOUR, 0, SYSDATETIME()), 0);
DECLARE @admin INT = (SELECT a.user_id FROM Administrator a JOIN User_Account u ON u.user_id = a.user_id WHERE u.username = N'admin');
DECLARE @hash VARCHAR(128) = (SELECT password_hash FROM User_Account WHERE username = N'recipient1');

IF @admin IS NULL OR @hash IS NULL
   OR NOT EXISTS (SELECT 1 FROM Food_Provider p JOIN User_Account u ON u.user_id = p.user_id WHERE u.username = N'provider1')
   OR NOT EXISTS (SELECT 1 FROM Recipient_Organization r JOIN User_Account u ON u.user_id = r.user_id WHERE u.username = N'recipient1')
    THROW 50001, 'The demo accounts admin, provider1 and recipient1 must exist. Run the app once first (it creates them). Nothing was inserted.', 1;

IF (SELECT COUNT(*) FROM Food_Category WHERE category_name IN
    (N'Bakery', N'Desserts', N'Prepared Meals', N'Meat and Poultry', N'Grains and Pasta',
     N'Fruits and Vegetables', N'Dairy', N'Beverages', N'Canned and Packaged')) < 9
    THROW 50002, 'The base food categories are missing. Run SampleData_Provider.sql first.', 1;

DECLARE @A TABLE (
    username NVARCHAR(50) NOT NULL PRIMARY KEY,
    email NVARCHAR(120) NOT NULL,
    acct_type CHAR(1) NOT NULL,
    acct_status VARCHAR(10) NOT NULL,
    org NVARCHAR(120) NOT NULL,
    kind VARCHAR(30) NOT NULL,
    reg VARCHAR(60) NOT NULL,
    contact NVARCHAR(100) NOT NULL,
    phone VARCHAR(25) NOT NULL,
    age_days INT NOT NULL
);
INSERT INTO @A (username, email, acct_type, acct_status, org, kind, reg, contact, phone, age_days) VALUES
(N'nilebistro',    N'nilebistro@demo.foodwaste.local',    'P', 'Active',  N'Nile Bistro',            'Restaurant',             'LIC-RS-3301', N'Karim Adel',    '01001110001', 260),
(N'freshmart',     N'freshmart@demo.foodwaste.local',     'P', 'Active',  N'FreshMart Supermarket',  'Supermarket',            'LIC-SM-4410', N'Salma Fouad',   '01001110002', 250),
(N'sunrisecafe',   N'sunrisecafe@demo.foodwaste.local',   'P', 'Pending', N'Sunrise Cafe',           'Other',                  'LIC-OT-5520', N'Omar Nabil',    '01001110003', 3),
(N'alnoor',        N'alnoor@demo.foodwaste.local',        'R', 'Active',  N'Al Noor Charity',        'Charity',                'REG-1001',    N'Huda Mansour',  '01001110011', 240),
(N'hopekitchen',   N'hopekitchen@demo.foodwaste.local',   'R', 'Active',  N'Hope Community Kitchen', 'Community Organization', 'REG-1002',    N'Tarek Salem',   '01001110012', 235),
(N'cairofoodbank', N'cairofoodbank@demo.foodwaste.local', 'R', 'Active',  N'Cairo Food Bank',        'Food Bank',              'REG-1003',    N'Mona Hassan',   '01001110013', 230),
(N'helpinghands',  N'helpinghands@demo.foodwaste.local',  'R', 'Active',  N'Helping Hands Society',  'Charity',                'REG-1004',    N'Ahmed Lotfy',   '01001110014', 228),
(N'baytalkhayr',   N'baytalkhayr@demo.foodwaste.local',   'R', 'Active',  N'Bayt Al Khayr',          'Community Organization', 'REG-1005',    N'Nadia Samir',   '01001110015', 226),
(N'shorouk',       N'shorouk@demo.foodwaste.local',       'R', 'Active',  N'Shorouk Relief',         'Charity',                'REG-1006',    N'Youssef Hamdy', '01001110016', 224),
(N'newhope',       N'newhope@demo.foodwaste.local',       'R', 'Pending', N'New Hope Foundation',    'Charity',                'REG-1007',    N'Laila Wael',    '01001110017', 2);

INSERT INTO User_Account (username, email, password_hash, account_status, created_at, phone, decision, decision_date, approved_by)
SELECT a.username, a.email, @hash, a.acct_status,
       DATEADD(DAY, -a.age_days, @today), a.phone,
       CASE WHEN a.acct_status = 'Active' THEN 'Approved' END,
       CASE WHEN a.acct_status = 'Active' THEN DATEADD(DAY, 1 - a.age_days, @today) END,
       CASE WHEN a.acct_status = 'Active' THEN @admin END
FROM @A a
WHERE NOT EXISTS (SELECT 1 FROM User_Account u WHERE u.username = a.username OR u.email = a.email);

INSERT INTO Food_Provider (user_id, business_name, business_type, license_number, description)
SELECT u.user_id, a.org, a.kind, a.reg, NULL
FROM @A a JOIN User_Account u ON u.username = a.username
WHERE a.acct_type = 'P' AND NOT EXISTS (SELECT 1 FROM Food_Provider p WHERE p.user_id = u.user_id);

INSERT INTO Recipient_Organization (user_id, organization_name, registration_number, organization_type, contact_person, capacity_description)
SELECT u.user_id, a.org, a.reg, a.kind, a.contact, NULL
FROM @A a JOIN User_Account u ON u.username = a.username
WHERE a.acct_type = 'R' AND NOT EXISTS (SELECT 1 FROM Recipient_Organization r WHERE r.user_id = u.user_id);

DECLARE @LOC TABLE (
    acct NVARCHAR(50) NOT NULL,
    name NVARCHAR(100) NOT NULL,
    street NVARCHAR(150) NOT NULL,
    area NVARCHAR(80) NOT NULL,
    city NVARCHAR(80) NOT NULL,
    notes NVARCHAR(255) NULL
);
INSERT INTO @LOC (acct, name, street, area, city, notes) VALUES
(N'provider1',  N'Downtown Counter',     N'5 Tahrir Square',         N'Downtown',  N'Cairo', N'Ask for the manager at the front counter.'),
(N'provider1',  N'Heliopolis Branch',    N'22 Baghdad Street',       N'Heliopolis', N'Cairo', NULL),
(N'nilebistro', N'Zamalek Kitchen',      N'8 Brazil Street',         N'Zamalek',   N'Cairo', N'Use the side door.'),
(N'freshmart',  N'FreshMart Nasr City',  N'40 Abbas El Akkad Street', N'Nasr City', N'Cairo', N'Loading dock at the back.');

INSERT INTO Pickup_Location (location_name, street, area, city, access_notes, provider_id)
SELECT l.name, l.street, l.area, l.city, l.notes, p.user_id
FROM @LOC l
JOIN User_Account u ON u.username = l.acct
JOIN Food_Provider p ON p.user_id = u.user_id
WHERE NOT EXISTS (SELECT 1 FROM Pickup_Location x WHERE x.provider_id = p.user_id AND x.location_name = l.name);

DECLARE @L TABLE (
    title NVARCHAR(150) NOT NULL PRIMARY KEY,
    acct NVARCHAR(50) NOT NULL,
    loc NVARCHAR(100) NOT NULL,
    st VARCHAR(10) NOT NULL,
    d INT NOT NULL,
    h INT NOT NULL,
    w INT NOT NULL,
    x INT NOT NULL,
    c INT NOT NULL,
    storage VARCHAR(20) NOT NULL,
    descr NVARCHAR(500) NULL
);
INSERT INTO @L (title, acct, loc, st, d, h, w, x, c, storage, descr) VALUES
(N'Sourdough loaves',          N'provider1', N'Main branch',      'Collected', -200,  9, 3,  30, 20, 'Room temperature', N'Baked yesterday and still fresh.'),
(N'Croissant trays',           N'provider1', N'Downtown Counter', 'Collected', -176, 10, 3,  24, 18, 'Room temperature', N'Butter croissants from the morning batch.'),
(N'Baladi bread bundle',       N'provider1', N'Main branch',      'Collected', -151,  9, 4,  36, 22, 'Room temperature', N'Baladi bread packed in bags of ten.'),
(N'Cheese pastries',           N'provider1', N'Main Kitchen',     'Collected', -128, 11, 3,  24, 16, 'Refrigerated',     N'Savoury cheese pastries.'),
(N'Day-old baguettes',         N'provider1', N'Heliopolis Branch','Collected', -109, 15, 3,  30, 24, 'Room temperature', N'Baguettes from yesterday.'),
(N'Chocolate cake slices',     N'provider1', N'Downtown Counter', 'Collected',  -92, 14, 3,  30, 20, 'Refrigerated',     N'Individually wrapped slices.'),
(N'Whole wheat rolls',         N'provider1', N'Main branch',      'Collected',  -77, 10, 4,  36, 18, 'Room temperature', NULL),
(N'Fruit tarts',               N'provider1', N'Main Kitchen',     'Collected',  -61, 13, 3,  24, 26, 'Refrigerated',     N'Tarts with seasonal fruit.'),
(N'Date and nut cookies',      N'provider1', N'Heliopolis Branch','Collected',  -45, 12, 4,  72, 30, 'Room temperature', N'Sealed trays and boxes.'),
(N'Breakfast muffins',         N'provider1', N'Main branch',      'Collected',  -33,  9, 3,  30, 20, 'Room temperature', N'Mixed flavours.'),
(N'Cinnamon rolls',            N'provider1', N'Downtown Counter', 'Collected',  -21, 10, 3,  24, 18, 'Room temperature', NULL),
(N'Cheese and thyme manakish', N'provider1', N'Main Kitchen',     'Collected',  -10, 11, 3,  24, 16, 'Room temperature', N'Baked this morning.'),
(N'Cream donuts',              N'provider1', N'Main branch',      'Expired',    -55,  8, 3,  20, 14, 'Refrigerated',     N'Cream-filled donuts.'),
(N'Cheesecake slices',         N'provider1', N'Downtown Counter', 'Expired',    -26, 13, 3,  24, 15, 'Refrigerated',     NULL),
(N'Fino bread packs',          N'provider1', N'Heliopolis Branch','Expired',    -14, 16, 2,  20, 20, 'Room temperature', N'Soft fino bread in packs of six.'),
(N'Mixed baked trays',         N'provider1', N'Main branch',      'Removed',    -40,  9, 3,  24, 12, 'Room temperature', N'Assorted baked goods.'),
(N'Evening bread basket',      N'provider1', N'Main branch',      'Available',    0,  2, 4,  14,  6, 'Room temperature', N'Assorted bread from today.'),
(N'Assorted pastries tray',    N'provider1', N'Downtown Counter', 'Available',    0,  5, 3,  17,  8, 'Room temperature', N'Mixed pastries from today.'),
(N'Whole grain loaves',        N'provider1', N'Main Kitchen',     'Available',    1,  4, 5,  40,  4, 'Room temperature', N'Whole grain loaves, sliced.'),
(N'Brownie box',               N'provider1', N'Heliopolis Branch','Available',    2,  3, 4,  60,  5, 'Room temperature', N'Boxes of chocolate brownies.'),
(N'Savoury scones',            N'provider1', N'Main branch',      'Available',    3,  6, 4,  48,  6, 'Room temperature', N'Cheese scones.'),
(N'Pita bread bags',           N'provider1', N'Downtown Counter', 'Reserved',     0,  3, 3,  30,  7, 'Room temperature', N'Fresh pita bread.'),
(N'Honey cake boxes',          N'provider1', N'Main Kitchen',     'Reserved',     1,  2, 4,  40,  9, 'Room temperature', N'Honey cake in family boxes.'),
(N'Lentil soup tubs',          N'nilebistro', N'Zamalek Kitchen', 'Collected',  -70, 17, 3,  24, 20, 'Refrigerated',     N'Lentil soup in sealed tubs.'),
(N'Grilled chicken trays',     N'nilebistro', N'Zamalek Kitchen', 'Collected',  -38, 18, 3,  20, 16, 'Refrigerated',     N'Grilled chicken with rice.'),
(N'Koshary family portions',   N'nilebistro', N'Zamalek Kitchen', 'Collected',  -15, 16, 3,  20, 18, 'Refrigerated',     N'Koshary in family portions.'),
(N'Vegetable lasagna',         N'nilebistro', N'Zamalek Kitchen', 'Expired',     -8, 17, 3,  20, 14, 'Refrigerated',     N'Vegetable lasagna trays.'),
(N'Rice and vegetable meals',  N'nilebistro', N'Zamalek Kitchen', 'Available',    1,  5, 4,  30,  6, 'Refrigerated',     N'Ready meals, packed individually.'),
(N'Surplus tomatoes crate',    N'freshmart', N'FreshMart Nasr City', 'Collected', -85, 10, 4,  48, 24, 'Room temperature', N'Ripe tomatoes, good for cooking.'),
(N'Milk cartons near date',    N'freshmart', N'FreshMart Nasr City', 'Collected', -50, 11, 3,  48, 24, 'Refrigerated',     N'Sealed milk cartons close to the best-before date.'),
(N'Mixed fruit boxes',         N'freshmart', N'FreshMart Nasr City', 'Collected', -22, 12, 4,  48, 20, 'Room temperature', N'Mixed seasonal fruit.'),
(N'Canned beans pallet',       N'freshmart', N'FreshMart Nasr City', 'Available',   2,  4, 5, 200,  5, 'Room temperature', N'Canned beans and dry pasta.'),
(N'Yoghurt multipacks',        N'freshmart', N'FreshMart Nasr City', 'Reserved',    0,  4, 3,  36,  8, 'Refrigerated',     N'Yoghurt multipacks.');

INSERT INTO Food_Listing (title, description, listing_status, pickup_window_start, pickup_window_end, expiry_date, storage_conditions, created_at, provider_id, location_id, removed_by, removal_reason, removal_date)
SELECT l.title, l.descr, l.st, s.start_at, DATEADD(HOUR, l.w, s.start_at), DATEADD(HOUR, l.x, s.start_at), l.storage, cr.created_at, u.user_id, loc.location_id,
       CASE WHEN l.st = 'Removed' THEN @admin END,
       CASE WHEN l.st = 'Removed' THEN N'Quantity and allergen details were incomplete.' END,
       CASE WHEN l.st = 'Removed' THEN DATEADD(HOUR, 2, cr.created_at) END
FROM @L l
JOIN User_Account u ON u.username = l.acct
JOIN Pickup_Location loc ON loc.provider_id = u.user_id AND loc.location_name = l.loc
CROSS APPLY (SELECT CASE WHEN l.d >= 0 THEN DATEADD(HOUR, l.h, DATEADD(DAY, l.d, @nowh))
                         ELSE DATEADD(HOUR, l.h, DATEADD(DAY, l.d, @today)) END AS start_at) s
CROSS APPLY (SELECT CASE WHEN s.start_at > SYSDATETIME() THEN DATEADD(HOUR, -l.c, SYSDATETIME())
                         ELSE DATEADD(HOUR, -l.c, s.start_at) END AS created_at) cr
WHERE NOT EXISTS (SELECT 1 FROM Food_Listing f WHERE f.provider_id = u.user_id AND f.title = l.title);

DECLARE @K TABLE (
    title NVARCHAR(150) NOT NULL PRIMARY KEY,
    listing_id INT NOT NULL,
    created_at DATETIME2(0) NOT NULL,
    start_at DATETIME2(0) NOT NULL,
    provider_id INT NOT NULL
);
INSERT INTO @K (title, listing_id, created_at, start_at, provider_id)
SELECT l.title, f.listing_id, f.created_at, f.pickup_window_start, f.provider_id
FROM @L l
JOIN User_Account u ON u.username = l.acct
JOIN Food_Listing f ON f.provider_id = u.user_id AND f.title = l.title;

DECLARE @I TABLE (
    title NVARCHAR(150) NOT NULL,
    item_no INT NOT NULL,
    item_name NVARCHAR(120) NOT NULL,
    qty DECIMAL(10,2) NOT NULL,
    unit VARCHAR(10) NOT NULL,
    allergen NVARCHAR(255) NULL,
    cat NVARCHAR(80) NOT NULL,
    PRIMARY KEY (title, item_no)
);
INSERT INTO @I (title, item_no, item_name, qty, unit, allergen, cat) VALUES
(N'Sourdough loaves',          1, N'Sourdough loaf',      15, 'piece', N'Gluten',             N'Bakery'),
(N'Sourdough loaves',          2, N'Bread flour',         10, 'kg',    N'Gluten',             N'Grains and Pasta'),
(N'Croissant trays',           1, N'Butter croissants',   40, 'piece', N'Gluten, milk',       N'Bakery'),
(N'Baladi bread bundle',       1, N'Baladi bread',        14, 'kg',    N'Gluten',             N'Bakery'),
(N'Cheese pastries',           1, N'Cheese pastry',       24, 'piece', N'Gluten, milk',       N'Bakery'),
(N'Day-old baguettes',         1, N'Baguettes',            9, 'kg',    N'Gluten',             N'Bakery'),
(N'Chocolate cake slices',     1, N'Chocolate cake slice',30, 'piece', N'Gluten, eggs, milk', N'Desserts'),
(N'Whole wheat rolls',         1, N'Whole wheat rolls',    8, 'kg',    N'Gluten',             N'Bakery'),
(N'Fruit tarts',               1, N'Fruit tart',          12, 'piece', N'Gluten, eggs, milk', N'Desserts'),
(N'Fruit tarts',               2, N'Custard cups',         6, 'box',   N'Milk, eggs',         N'Desserts'),
(N'Date and nut cookies',      1, N'Date cookies',         5, 'kg',    N'Gluten, nuts',       N'Desserts'),
(N'Date and nut cookies',      2, N'Almond biscuits',      3, 'box',   N'Gluten, nuts',       N'Bakery'),
(N'Breakfast muffins',         1, N'Muffins',              7, 'kg',    N'Gluten, eggs, milk', N'Bakery'),
(N'Cinnamon rolls',            1, N'Cinnamon rolls',       6, 'kg',    N'Gluten, milk',       N'Bakery'),
(N'Cheese and thyme manakish', 1, N'Cheese manakish',     16, 'piece', N'Gluten, milk',       N'Bakery'),
(N'Cheese and thyme manakish', 2, N'Thyme manakish',      16, 'piece', N'Gluten',             N'Bakery'),
(N'Cream donuts',              1, N'Cream donut',         20, 'piece', N'Gluten, milk, eggs', N'Desserts'),
(N'Cheesecake slices',         1, N'Cheesecake slice',    14, 'piece', N'Gluten, milk, eggs', N'Desserts'),
(N'Fino bread packs',          1, N'Fino bread pack',     25, 'piece', N'Gluten',             N'Bakery'),
(N'Mixed baked trays',         1, N'Mixed baked goods',    5, 'box',   NULL,                  N'Bakery'),
(N'Evening bread basket',      1, N'Assorted bread',      30, 'piece', N'Gluten',             N'Bakery'),
(N'Evening bread basket',      2, N'Bread sticks',        10, 'box',   N'Gluten',             N'Bakery'),
(N'Assorted pastries tray',    1, N'Mixed pastries',       3, 'box',   N'Gluten, milk',       N'Bakery'),
(N'Whole grain loaves',        1, N'Whole grain loaf',    20, 'piece', N'Gluten',             N'Bakery'),
(N'Brownie box',               1, N'Brownies',             6, 'box',   N'Gluten, eggs, nuts', N'Desserts'),
(N'Savoury scones',            1, N'Cheese scones',       24, 'piece', N'Gluten, milk',       N'Bakery'),
(N'Pita bread bags',           1, N'Pita bread',          20, 'piece', N'Gluten',             N'Bakery'),
(N'Honey cake boxes',          1, N'Honey cake',           8, 'box',   N'Gluten, eggs',       N'Desserts'),
(N'Lentil soup tubs',          1, N'Lentil soup',         25, 'liter', N'Celery',             N'Prepared Meals'),
(N'Grilled chicken trays',     1, N'Grilled chicken',     12, 'kg',    NULL,                  N'Meat and Poultry'),
(N'Grilled chicken trays',     2, N'Rice',                 8, 'kg',    NULL,                  N'Grains and Pasta'),
(N'Koshary family portions',   1, N'Koshary',             40, 'meal',  N'Gluten',             N'Prepared Meals'),
(N'Vegetable lasagna',         1, N'Vegetable lasagna',   30, 'meal',  N'Gluten, milk',       N'Prepared Meals'),
(N'Rice and vegetable meals',  1, N'Rice with vegetables',50, 'meal',  NULL,                  N'Prepared Meals'),
(N'Surplus tomatoes crate',    1, N'Tomatoes',            60, 'kg',    NULL,                  N'Fruits and Vegetables'),
(N'Milk cartons near date',    1, N'Fresh milk',          48, 'liter', N'Milk',               N'Dairy'),
(N'Mixed fruit boxes',         1, N'Mixed fruit',         45, 'kg',    NULL,                  N'Fruits and Vegetables'),
(N'Mixed fruit boxes',         2, N'Orange juice',        20, 'liter', NULL,                  N'Beverages'),
(N'Canned beans pallet',       1, N'Canned beans',       120, 'piece', NULL,                  N'Canned and Packaged'),
(N'Canned beans pallet',       2, N'Pasta',               30, 'kg',    N'Gluten',             N'Grains and Pasta'),
(N'Yoghurt multipacks',        1, N'Yoghurt multipack',   40, 'box',   N'Milk',               N'Dairy');

INSERT INTO Listing_Food_Item (listing_id, item_no, item_name, quantity, unit, allergen_notes, category_id)
SELECT k.listing_id, i.item_no, i.item_name, i.qty, i.unit, i.allergen, c.category_id
FROM @I i
JOIN @K k ON k.title = i.title
JOIN Food_Category c ON c.category_name = i.cat
WHERE NOT EXISTS (SELECT 1 FROM Listing_Food_Item x WHERE x.listing_id = k.listing_id);

DECLARE @R TABLE (
    title NVARCHAR(150) NOT NULL,
    recip NVARCHAR(50) NOT NULL,
    st VARCHAR(10) NOT NULL,
    g INT NOT NULL,
    mins INT NULL,
    msg NVARCHAR(500) NULL,
    PRIMARY KEY (title, recip)
);
INSERT INTO @R (title, recip, st, g, mins, msg) VALUES
(N'Sourdough loaves',          N'alnoor',        'Accepted',  2,  14, N'We are feeding about 40 people this weekend.'),
(N'Croissant trays',           N'hopekitchen',   'Accepted',  3,  25, N'Our breakfast programme can use these.'),
(N'Croissant trays',           N'helpinghands',  'Rejected',  2,  85, NULL),
(N'Baladi bread bundle',       N'cairofoodbank', 'Accepted',  2,   8, N'We can collect with two volunteers.'),
(N'Cheese pastries',           N'recipient1',    'Accepted',  5,  31, N'Thank you, we will be there on time.'),
(N'Day-old baguettes',         N'baytalkhayr',   'Accepted',  1,  47, NULL),
(N'Day-old baguettes',         N'alnoor',        'Rejected',  1,  47, N'We can collect at any time.'),
(N'Chocolate cake slices',     N'shorouk',       'Accepted',  4,   6, N'For a children event on Friday.'),
(N'Whole wheat rolls',         N'alnoor',        'Accepted',  2,  19, NULL),
(N'Fruit tarts',               N'hopekitchen',   'Accepted',  3,  62, N'We would like all of it, please.'),
(N'Fruit tarts',               N'recipient1',    'Rejected',  2, 122, NULL),
(N'Date and nut cookies',      N'helpinghands',  'Accepted',  2,  22, NULL),
(N'Breakfast muffins',         N'cairofoodbank', 'Accepted',  3,   9, NULL),
(N'Cinnamon rolls',            N'recipient1',    'Accepted',  4,  38, N'Our team will collect them after lunch.'),
(N'Cinnamon rolls',            N'baytalkhayr',   'Rejected',  2, 158, NULL),
(N'Cheese and thyme manakish', N'shorouk',       'Accepted',  1,  17, NULL),
(N'Cream donuts',              N'helpinghands',  'Cancelled', 3, 180, N'Sorry, we no longer have transport.'),
(N'Fino bread packs',          N'baytalkhayr',   'Accepted',  2,  29, NULL),
(N'Evening bread basket',      N'alnoor',        'Pending',   2, NULL, N'We can collect right after the window opens.'),
(N'Evening bread basket',      N'hopekitchen',   'Pending',   3, NULL, NULL),
(N'Assorted pastries tray',    N'recipient1',    'Pending',   1, NULL, N'We will send two volunteers.'),
(N'Savoury scones',            N'cairofoodbank', 'Pending',   2, NULL, NULL),
(N'Savoury scones',            N'shorouk',       'Pending',   3, NULL, N'We can take everything.'),
(N'Pita bread bags',           N'hopekitchen',   'Accepted',  2,  11, NULL),
(N'Pita bread bags',           N'baytalkhayr',   'Rejected',  1,  71, NULL),
(N'Honey cake boxes',          N'helpinghands',  'Accepted',  3,  16, N'Perfect for our weekly distribution.'),
(N'Lentil soup tubs',          N'alnoor',        'Accepted',  2,  21, NULL),
(N'Grilled chicken trays',     N'recipient1',    'Accepted',  3,  35, NULL),
(N'Grilled chicken trays',     N'hopekitchen',   'Rejected',  2,  95, NULL),
(N'Koshary family portions',   N'cairofoodbank', 'Accepted',  2,  13, NULL),
(N'Rice and vegetable meals',  N'shorouk',       'Pending',   2, NULL, NULL),
(N'Surplus tomatoes crate',    N'helpinghands',  'Accepted',  3,  44, NULL),
(N'Milk cartons near date',    N'baytalkhayr',   'Accepted',  2,  10, NULL),
(N'Mixed fruit boxes',         N'alnoor',        'Accepted',  2,  27, NULL),
(N'Mixed fruit boxes',         N'shorouk',       'Rejected',  1,  87, NULL),
(N'Canned beans pallet',       N'hopekitchen',   'Pending',   2, NULL, N'We can collect with a van.'),
(N'Yoghurt multipacks',        N'cairofoodbank', 'Accepted',  2,  15, NULL);

INSERT INTO Collection_Request (request_date, request_status, message, recipient_id, listing_id)
SELECT DATEADD(HOUR, r.g, k.created_at), r.st, r.msg, u.user_id, k.listing_id
FROM @R r
JOIN @K k ON k.title = r.title
JOIN User_Account u ON u.username = r.recip
WHERE NOT EXISTS (SELECT 1 FROM Collection_Request x WHERE x.listing_id = k.listing_id AND x.recipient_id = u.user_id);

DECLARE @Q TABLE (
    request_id INT NOT NULL PRIMARY KEY,
    title NVARCHAR(150) NOT NULL,
    st VARCHAR(10) NOT NULL,
    request_date DATETIME2(0) NOT NULL,
    mins INT NULL,
    provider_id INT NOT NULL,
    recipient_id INT NOT NULL
);
INSERT INTO @Q (request_id, title, st, request_date, mins, provider_id, recipient_id)
SELECT cr.request_id, r.title, r.st, cr.request_date, r.mins, k.provider_id, cr.recipient_id
FROM @R r
JOIN @K k ON k.title = r.title
JOIN User_Account u ON u.username = r.recip
JOIN Collection_Request cr ON cr.listing_id = k.listing_id AND cr.recipient_id = u.user_id;

INSERT INTO Request_Status_Log (request_id, log_no, new_status, changed_at, note)
SELECT q.request_id, 1, 'Pending', q.request_date, N'Request submitted'
FROM @Q q
WHERE NOT EXISTS (SELECT 1 FROM Request_Status_Log l WHERE l.request_id = q.request_id AND l.log_no = 1);

INSERT INTO Request_Status_Log (request_id, log_no, new_status, changed_at, note)
SELECT q.request_id, 2, q.st, DATEADD(MINUTE, q.mins, q.request_date),
       CASE q.st WHEN 'Accepted'  THEN N'Accepted by the provider'
                 WHEN 'Rejected'  THEN N'Rejected by the provider'
                 ELSE N'Cancelled by the recipient' END
FROM @Q q
WHERE q.st <> 'Pending'
  AND NOT EXISTS (SELECT 1 FROM Request_Status_Log l WHERE l.request_id = q.request_id AND l.log_no = 2);

INSERT INTO Scheduled_Collection (scheduled_time, collection_status, provider_confirmed_at, recipient_confirmed_at, request_id)
SELECT DATEADD(MINUTE, 30, k.start_at),
       CASE l.st WHEN 'Collected' THEN 'Completed' WHEN 'Reserved' THEN 'Scheduled' ELSE 'Missed' END,
       CASE WHEN l.st = 'Collected' THEN DATEADD(MINUTE, 35, k.start_at) END,
       CASE WHEN l.st = 'Collected' THEN DATEADD(MINUTE, 40 + (q.request_id % 4) * 5, k.start_at) END,
       q.request_id
FROM @Q q
JOIN @K k ON k.title = q.title
JOIN @L l ON l.title = q.title
WHERE q.st = 'Accepted'
  AND NOT EXISTS (SELECT 1 FROM Scheduled_Collection s WHERE s.request_id = q.request_id);

DECLARE @F TABLE (
    title NVARCHAR(150) NOT NULL PRIMARY KEY,
    rating INT NOT NULL,
    cmt NVARCHAR(500) NULL,
    delay INT NOT NULL
);
INSERT INTO @F (title, rating, cmt, delay) VALUES
(N'Sourdough loaves',          5, N'Fresh and generous portions. Thank you!',      6),
(N'Croissant trays',           4, NULL,                                            20),
(N'Baladi bread bundle',       5, N'Very smooth handover.',                         3),
(N'Cheese pastries',           4, N'Great quality and an easy pickup.',            12),
(N'Day-old baguettes',         3, N'Fine overall, but a few loaves were quite hard.', 8),
(N'Chocolate cake slices',     5, NULL,                                            30),
(N'Fruit tarts',               4, N'Nice tarts and a friendly team.',               5),
(N'Date and nut cookies',      5, NULL,                                            10),
(N'Cinnamon rolls',            5, N'The kids loved them.',                          4),
(N'Lentil soup tubs',          5, N'Warm and well packed.',                         2),
(N'Grilled chicken trays',     4, NULL,                                            15),
(N'Koshary family portions',   3, N'The pickup started 20 minutes late.',           6),
(N'Surplus tomatoes crate',    4, NULL,                                            24),
(N'Mixed fruit boxes',         5, N'Really good produce.',                          9);

INSERT INTO Collection_Feedback (rating, comment, feedback_date, collection_id)
SELECT f.rating, f.cmt, DATEADD(HOUR, f.delay, sc.recipient_confirmed_at), sc.collection_id
FROM @F f
JOIN @Q q ON q.title = f.title AND q.st = 'Accepted'
JOIN Scheduled_Collection sc ON sc.request_id = q.request_id
WHERE sc.collection_status = 'Completed'
  AND NOT EXISTS (SELECT 1 FROM Collection_Feedback x WHERE x.collection_id = sc.collection_id);

INSERT INTO User_Notification (notification_type, message, created_at, is_read, user_id)
SELECT n.t, n.m, n.ts, CASE WHEN n.ts < DATEADD(DAY, -3, SYSDATETIME()) THEN 1 ELSE 0 END, n.uid
FROM (
    SELECT 'Request Received' AS t,
           N'New request for "' + q.title + N'" from ' + ro.organization_name AS m,
           q.request_date AS ts, q.provider_id AS uid
    FROM @Q q JOIN Recipient_Organization ro ON ro.user_id = q.recipient_id
    UNION ALL
    SELECT 'Request ' + q.st,
           N'Your request for "' + q.title + N'" was ' + LOWER(q.st) + N'.',
           DATEADD(MINUTE, q.mins, q.request_date), q.recipient_id
    FROM @Q q WHERE q.st IN ('Accepted', 'Rejected')
    UNION ALL
    SELECT 'Account Approved', N'Your account was approved. Welcome to Food Waste Rescue.',
           u.decision_date, u.user_id
    FROM @A a JOIN User_Account u ON u.username = a.username
    WHERE a.acct_status = 'Active' AND u.decision_date IS NOT NULL
) n
WHERE NOT EXISTS (SELECT 1 FROM User_Notification x
                  WHERE x.user_id = n.uid AND x.notification_type = n.t
                    AND x.message = n.m AND x.created_at = n.ts);

COMMIT TRANSACTION;

SELECT 'User_Account' AS table_name, COUNT(*) AS row_count FROM User_Account
UNION ALL SELECT 'Food_Provider', COUNT(*) FROM Food_Provider
UNION ALL SELECT 'Recipient_Organization', COUNT(*) FROM Recipient_Organization
UNION ALL SELECT 'Pickup_Location', COUNT(*) FROM Pickup_Location
UNION ALL SELECT 'Food_Listing', COUNT(*) FROM Food_Listing
UNION ALL SELECT 'Listing_Food_Item', COUNT(*) FROM Listing_Food_Item
UNION ALL SELECT 'Collection_Request', COUNT(*) FROM Collection_Request
UNION ALL SELECT 'Request_Status_Log', COUNT(*) FROM Request_Status_Log
UNION ALL SELECT 'Scheduled_Collection', COUNT(*) FROM Scheduled_Collection
UNION ALL SELECT 'Collection_Feedback', COUNT(*) FROM Collection_Feedback
UNION ALL SELECT 'User_Notification', COUNT(*) FROM User_Notification;

SELECT u.username, f.listing_status, COUNT(*) AS listings
FROM Food_Listing f JOIN User_Account u ON u.user_id = f.provider_id
GROUP BY u.username, f.listing_status
ORDER BY u.username, f.listing_status;
GO
