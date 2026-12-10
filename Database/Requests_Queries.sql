USE FoodWasteRescue;
GO
-- Requests, collections and feedback queries (copied from the page models).
-- Set the sample values before running. Everything is rolled back.

-- Provider/Requests : OnGet (requestsSql)
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
SELECT r.request_id, l.title, o.organization_name, o.contact_person, r.request_date, r.message
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE l.provider_id = @me AND r.request_status = 'Pending'
ORDER BY r.request_date
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Provider/Requests : OnGet (collectionsSql)
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
SELECT c.collection_id, l.title, o.organization_name, c.scheduled_time, l.pickup_window_end,
       c.collection_status, c.provider_confirmed_at, c.recipient_confirmed_at, f.rating, f.comment
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
LEFT JOIN Collection_Feedback f ON f.collection_id = c.collection_id
WHERE l.provider_id = @me
ORDER BY c.scheduled_time DESC
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Provider/Requests : OnPostAccept (sql)
DECLARE @id INT = 1;
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @listing INT, @ok INT = 0;
DECLARE @others TABLE (request_id INT, recipient_id INT);

SELECT @listing = listing_id FROM Collection_Request WHERE request_id = @id;

-- reserving first locks the listing, so two requests cannot both be accepted
UPDATE Food_Listing SET listing_status = 'Reserved'
WHERE listing_id = @listing AND provider_id = @me AND listing_status = 'Available'
  AND expiry_date > SYSDATETIME() AND pickup_window_end > SYSDATETIME();

IF @@ROWCOUNT = 1
BEGIN
    UPDATE Collection_Request SET request_status = 'Accepted'
    WHERE request_id = @id AND request_status = 'Pending';
    SET @ok = @@ROWCOUNT;
END

IF @ok = 0
BEGIN
    ROLLBACK;
    SELECT 0;
    RETURN;
END

INSERT INTO Scheduled_Collection (scheduled_time, request_id)
SELECT CASE WHEN pickup_window_start > SYSDATETIME() THEN pickup_window_start ELSE SYSDATETIME() END, @id
FROM Food_Listing WHERE listing_id = @listing;

UPDATE Collection_Request SET request_status = 'Rejected'
OUTPUT inserted.request_id, inserted.recipient_id INTO @others
WHERE listing_id = @listing AND request_status = 'Pending';

INSERT INTO Request_Status_Log (request_id, log_no, new_status)
SELECT x.request_id,
       ISNULL((SELECT MAX(log_no) FROM Request_Status_Log g WHERE g.request_id = x.request_id), 0) + 1,
       x.status
FROM (SELECT @id AS request_id, 'Accepted' AS status
      UNION ALL SELECT request_id, 'Rejected' FROM @others) x;

INSERT INTO User_Notification (notification_type, message, user_id)
SELECT 'Request Accepted', N'Your request for ' + l.title + N' was accepted.', r.recipient_id
FROM Collection_Request r JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE r.request_id = @id;

INSERT INTO User_Notification (notification_type, message, user_id)
SELECT 'Request Rejected', N'Your request for ' + l.title + N' was rejected.', o.recipient_id
FROM @others o JOIN Food_Listing l ON l.listing_id = @listing;

SELECT 1;
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Provider/Requests : OnPostReject (sql)
DECLARE @id INT = 1;
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE r SET request_status = 'Rejected'
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE r.request_id = @id AND l.provider_id = @me AND r.request_status = 'Pending';
SET @rows = @@ROWCOUNT;

IF @rows = 1
BEGIN
    INSERT INTO Request_Status_Log (request_id, log_no, new_status)
    SELECT @id, ISNULL(MAX(log_no), 0) + 1, 'Rejected' FROM Request_Status_Log WHERE request_id = @id;

    INSERT INTO User_Notification (notification_type, message, user_id)
    SELECT 'Request Rejected', N'Your request for ' + l.title + N' was rejected.', r.recipient_id
    FROM Collection_Request r JOIN Food_Listing l ON l.listing_id = r.listing_id
    WHERE r.request_id = @id;
END
SELECT @rows;
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Provider/Requests : OnPostConfirm (sql)
DECLARE @id INT = 1;
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE c SET provider_confirmed_at = SYSDATETIME()
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE c.collection_id = @id AND l.provider_id = @me
  AND c.collection_status = 'Scheduled' AND c.provider_confirmed_at IS NULL;
SET @rows = @@ROWCOUNT;

IF @rows = 1
BEGIN
    UPDATE Scheduled_Collection SET collection_status = 'Completed'
    WHERE collection_id = @id AND provider_confirmed_at IS NOT NULL AND recipient_confirmed_at IS NOT NULL;

    IF @@ROWCOUNT = 1
        UPDATE l SET listing_status = 'Collected'
        FROM Food_Listing l
        JOIN Collection_Request r ON r.listing_id = l.listing_id
        JOIN Scheduled_Collection c ON c.request_id = r.request_id
        WHERE c.collection_id = @id AND l.listing_status = 'Reserved';
END
SELECT @rows;
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Provider/Requests : OnPostMissed (sql)
DECLARE @id INT = 1;
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE c SET collection_status = 'Missed'
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE c.collection_id = @id AND l.provider_id = @me AND c.collection_status = 'Scheduled'
  AND c.recipient_confirmed_at IS NULL AND l.pickup_window_end < SYSDATETIME();
SET @rows = @@ROWCOUNT;

IF @rows = 1
    UPDATE l SET listing_status = 'Expired'
    FROM Food_Listing l
    JOIN Collection_Request r ON r.listing_id = l.listing_id
    JOIN Scheduled_Collection c ON c.request_id = r.request_id
    WHERE c.collection_id = @id AND l.listing_status = 'Reserved';
SELECT @rows;
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Recipient/Pickups : OnGet (sql)
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
SELECT c.collection_id, l.title, p.business_name,
       loc.street + N', ' + loc.area + N', ' + loc.city,
       c.scheduled_time, l.pickup_window_end, c.collection_status,
       c.provider_confirmed_at, c.recipient_confirmed_at, f.rating, f.comment
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Food_Provider p ON p.user_id = l.provider_id
JOIN Pickup_Location loc ON loc.location_id = l.location_id
LEFT JOIN Collection_Feedback f ON f.collection_id = c.collection_id
WHERE r.recipient_id = @me
ORDER BY c.scheduled_time DESC
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Recipient/Pickups : OnPostConfirm (sql)
DECLARE @id INT = 1;
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE c SET recipient_confirmed_at = SYSDATETIME()
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE c.collection_id = @id AND r.recipient_id = @me
  AND c.collection_status = 'Scheduled' AND c.recipient_confirmed_at IS NULL;
SET @rows = @@ROWCOUNT;

IF @rows = 1
BEGIN
    UPDATE Scheduled_Collection SET collection_status = 'Completed'
    WHERE collection_id = @id AND provider_confirmed_at IS NOT NULL AND recipient_confirmed_at IS NOT NULL;

    IF @@ROWCOUNT = 1
        UPDATE l SET listing_status = 'Collected'
        FROM Food_Listing l
        JOIN Collection_Request r ON r.listing_id = l.listing_id
        JOIN Scheduled_Collection c ON c.request_id = r.request_id
        WHERE c.collection_id = @id AND l.listing_status = 'Reserved';
END
SELECT @rows;
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Recipient/Pickups : OnPostFeedback (sql)
DECLARE @comment NVARCHAR(500) = N'Sample';
DECLARE @id INT = 1;
DECLARE @me INT = 1;
DECLARE @rating INT = 5;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO Collection_Feedback (rating, comment, collection_id)
SELECT @rating, @comment, c.collection_id
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE c.collection_id = @id AND r.recipient_id = @me AND c.collection_status = 'Completed'
  AND NOT EXISTS (SELECT 1 FROM Collection_Feedback f WHERE f.collection_id = c.collection_id);
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Recipient/Requests : OnGet (sql)
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
SELECT r.request_id, l.title, p.business_name, r.request_date, r.request_status, r.message
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Food_Provider p ON p.user_id = l.provider_id
WHERE r.recipient_id = @me
ORDER BY r.request_date DESC
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Recipient/Requests : OnPostCancel (sql)
DECLARE @id INT = 1;
DECLARE @me INT = 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE Collection_Request SET request_status = 'Cancelled'
WHERE request_id = @id AND recipient_id = @me AND request_status = 'Pending';
SET @rows = @@ROWCOUNT;

IF @rows = 1
    INSERT INTO Request_Status_Log (request_id, log_no, new_status)
    SELECT @id, ISNULL(MAX(log_no), 0) + 1, 'Cancelled' FROM Request_Status_Log WHERE request_id = @id;
SELECT @rows;
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Recipient/index : OnGet (sql)
DECLARE @me INT = 1;
DECLARE @q NVARCHAR(150) = N'';
SET XACT_ABORT ON;
BEGIN TRANSACTION;
SELECT l.listing_id, l.title, l.description, p.business_name,
       loc.location_name + N', ' + loc.area + N', ' + loc.city,
       l.pickup_window_start, l.pickup_window_end, l.expiry_date, l.storage_conditions,
       (SELECT STRING_AGG(CAST(CONCAT(i.item_name, N' (', FORMAT(i.quantity, '0.##'), N' ', i.unit, N')',
                   CASE WHEN i.allergen_notes IS NULL THEN N'' ELSE N' - allergens: ' + i.allergen_notes END)
                   AS NVARCHAR(MAX)), N'; ')
        FROM Listing_Food_Item i WHERE i.listing_id = l.listing_id),
       (SELECT TOP 1 r.request_status FROM Collection_Request r
        WHERE r.listing_id = l.listing_id AND r.recipient_id = @me
              AND r.request_status IN ('Pending','Accepted'))
FROM Food_Listing l
JOIN Food_Provider p ON p.user_id = l.provider_id
JOIN User_Account u ON u.user_id = p.user_id AND u.account_status = 'Active'
JOIN Pickup_Location loc ON loc.location_id = l.location_id
WHERE l.listing_status = 'Available'
  AND l.expiry_date > SYSDATETIME() AND l.pickup_window_end > SYSDATETIME()
  AND (@q = N'' OR l.title LIKE N'%' + @q + N'%' OR p.business_name LIKE N'%' + @q + N'%'
       OR loc.area LIKE N'%' + @q + N'%')
ORDER BY l.pickup_window_end
IF @@TRANCOUNT > 0 ROLLBACK;
GO

-- Recipient/index : OnPostRequest (sql)
DECLARE @listing INT = 1;
DECLARE @me INT = 1;
DECLARE @message NVARCHAR(500) = N'Sample';
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @id INT;

INSERT INTO Collection_Request (message, recipient_id, listing_id)
SELECT @message, @me, l.listing_id
FROM Food_Listing l WITH (UPDLOCK)
WHERE l.listing_id = @listing AND l.listing_status = 'Available'
  AND l.expiry_date > SYSDATETIME() AND l.pickup_window_end > SYSDATETIME()
  AND NOT EXISTS (SELECT 1 FROM Collection_Request r
                  WHERE r.listing_id = l.listing_id AND r.recipient_id = @me
                        AND r.request_status IN ('Pending','Accepted'));

IF @@ROWCOUNT = 1
BEGIN
    SET @id = SCOPE_IDENTITY();
    INSERT INTO Request_Status_Log (request_id, log_no, new_status) VALUES (@id, 1, 'Pending');
    INSERT INTO User_Notification (notification_type, message, user_id)
    SELECT 'Request Received', o.organization_name + N' requested ' + l.title, l.provider_id
    FROM Food_Listing l
    JOIN Recipient_Organization o ON o.user_id = @me
    WHERE l.listing_id = @listing;
END
SELECT ISNULL(@id, 0);
IF @@TRANCOUNT > 0 ROLLBACK;
GO
