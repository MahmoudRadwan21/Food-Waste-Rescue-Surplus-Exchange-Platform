/* ============================================================
   Provider indexes
   SQL Server does not index foreign keys on its own. These cover the filters
   and joins used by the provider pages and the impact report.
   Safe to run more than once.
   ============================================================ */

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Listing_Provider_Status' AND object_id = OBJECT_ID('Food_Listing'))
    CREATE INDEX IX_Listing_Provider_Status ON Food_Listing (provider_id, listing_status) INCLUDE (expiry_date);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Request_Listing' AND object_id = OBJECT_ID('Collection_Request'))
    CREATE INDEX IX_Request_Listing ON Collection_Request (listing_id, request_status) INCLUDE (request_date, recipient_id);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Collection_Status_Time' AND object_id = OBJECT_ID('Scheduled_Collection'))
    CREATE INDEX IX_Collection_Status_Time ON Scheduled_Collection (collection_status, scheduled_time) INCLUDE (request_id);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Location_Provider' AND object_id = OBJECT_ID('Pickup_Location'))
    CREATE INDEX IX_Location_Provider ON Pickup_Location (provider_id);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Category' AND object_id = OBJECT_ID('Listing_Food_Item'))
    CREATE INDEX IX_Item_Category ON Listing_Food_Item (category_id);
