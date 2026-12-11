USE FoodWasteRescue;
GO
-- Provider part: base food categories (safe to run more than once)
INSERT INTO Food_Category (category_name, description)
SELECT v.n, v.d
FROM (VALUES
    (N'Bakery',              N'Bread, pastries and baked goods'),
    (N'Dairy',               N'Milk, cheese, yogurt and eggs'),
    (N'Fruits and Vegetables', N'Fresh fruits and vegetables'),
    (N'Meat and Poultry',    N'Fresh or cooked meat and poultry'),
    (N'Prepared Meals',      N'Cooked meals ready to eat'),
    (N'Beverages',           N'Juices, water and soft drinks'),
    (N'Canned and Packaged', N'Canned food and sealed packaged goods'),
    (N'Grains and Pasta',    N'Rice, pasta, flour and cereals'),
    (N'Desserts',            N'Cakes, sweets and desserts'),
    (N'Other',               N'Anything that does not fit the other categories')
) AS v(n, d)
WHERE NOT EXISTS (SELECT 1 FROM Food_Category c WHERE c.category_name = v.n);
GO
