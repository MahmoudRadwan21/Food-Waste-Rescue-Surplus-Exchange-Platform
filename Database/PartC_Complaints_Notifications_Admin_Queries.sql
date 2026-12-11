USE FoodWasteRescue;
GO
/* Part C - Complaints, Notifications, Admin Monitoring and Reports
   The Razor Page handlers use parameterized versions of these statements.
   Replace sample IDs before testing. Do not run destructive examples on production data.
*/

-- 1) Submit a complaint about a listing (exactly one target must be supplied).
DECLARE @filedBy INT = 1, @listingId INT = 1;
INSERT INTO User_Complaint(subject, description, filed_by, listing_id)
VALUES (N'Listing concern', N'Description of the issue.', @filedBy, @listingId);
GO

-- 2) Submit a complaint about a collection.
DECLARE @filedBy INT = 1, @collectionId INT = 1;
INSERT INTO User_Complaint(subject, description, filed_by, collection_id)
VALUES (N'Pickup concern', N'Description of the issue.', @filedBy, @collectionId);
GO

-- 3) Submit a complaint about another user (cannot report yourself).
DECLARE @filedBy INT = 1, @reportedUserId INT = 2;
IF @filedBy <> @reportedUserId
    INSERT INTO User_Complaint(subject, description, filed_by, reported_user_id)
    VALUES (N'User concern', N'Description of the issue.', @filedBy, @reportedUserId);
GO

-- 4) User complaint history.
DECLARE @me INT = 1;
SELECT complaint_id, subject, complaint_status, complaint_date, resolution_note
FROM User_Complaint WHERE filed_by = @me ORDER BY complaint_date DESC;
GO

-- 5) Admin complaint queue with submitter and target.
SELECT c.complaint_id, c.subject, c.description, c.complaint_status, c.complaint_date,
       c.listing_id, c.collection_id, c.reported_user_id, c.resolution_note,
       COALESCE(a.full_name,p.business_name,o.organization_name,u.username) AS filed_by
FROM User_Complaint c
JOIN User_Account u ON u.user_id=c.filed_by
LEFT JOIN Administrator a ON a.user_id=u.user_id
LEFT JOIN Food_Provider p ON p.user_id=u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id=u.user_id
ORDER BY c.complaint_date DESC;
GO

-- 6) Admin changes complaint status and records its resolution.
DECLARE @complaintId INT = 1, @adminId INT = 1;
DECLARE @status VARCHAR(15) = 'Under Review';
DECLARE @note NVARCHAR(500) = N'Complaint is being reviewed.';
UPDATE User_Complaint
SET complaint_status=@status, resolution_note=@note,
    resolved_by=CASE WHEN @status IN ('Resolved','Dismissed') THEN @adminId ELSE NULL END,
    resolved_date=CASE WHEN @status IN ('Resolved','Dismissed') THEN SYSDATETIME() ELSE NULL END
WHERE complaint_id=@complaintId;
INSERT INTO User_Notification(notification_type,message,user_id)
SELECT 'Complaint Update', N'Your complaint status was updated to ' + @status + N'.', filed_by
FROM User_Complaint WHERE complaint_id=@complaintId;
GO

-- 7) Notifications for the signed-in user.
DECLARE @me INT = 1;
SELECT notification_id, notification_type, message, created_at, is_read
FROM User_Notification WHERE user_id=@me ORDER BY created_at DESC;
GO

-- 8) Mark one notification read / mark all notifications read.
DECLARE @me INT = 1, @notificationId INT = 1;
UPDATE User_Notification SET is_read=1
WHERE notification_id=@notificationId AND user_id=@me;
UPDATE User_Notification SET is_read=1
WHERE user_id=@me AND is_read=0;
GO

-- 9) Notify all administrators that a new complaint was submitted.
DECLARE @newComplaintId INT = 1;
INSERT INTO User_Notification(notification_type,message,user_id)
SELECT 'Complaint Update', N'New complaint #' + CAST(@newComplaintId AS NVARCHAR(20)) + N' needs review.', user_id
FROM Administrator;
GO

-- 10) Admin listing monitoring.
SELECT l.listing_id,l.title,p.business_name,l.listing_status,l.created_at,l.expiry_date,
       l.removal_reason,(SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id=l.listing_id) AS request_count
FROM Food_Listing l JOIN Food_Provider p ON p.user_id=l.provider_id
ORDER BY l.created_at DESC;
GO

-- 11) Remove an available/reserved listing with an audit reason.
DECLARE @listingId INT = 1, @adminId INT = 1;
DECLARE @reason NVARCHAR(255) = N'Removed after admin review.';
UPDATE Food_Listing
SET listing_status='Removed', removed_by=@adminId, removal_reason=@reason, removal_date=SYSDATETIME()
WHERE listing_id=@listingId AND listing_status IN ('Available','Reserved');
GO

-- 12) Admin request monitoring.
SELECT r.request_id,l.title,p.business_name,o.organization_name,r.request_date,r.request_status,
       c.collection_status,c.scheduled_time
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id=r.listing_id
JOIN Food_Provider p ON p.user_id=l.provider_id
JOIN Recipient_Organization o ON o.user_id=r.recipient_id
LEFT JOIN Scheduled_Collection c ON c.request_id=r.request_id
ORDER BY r.request_date DESC;
GO

-- 13) Admin dashboard headline statistics.
SELECT
 (SELECT COUNT(*) FROM User_Complaint WHERE complaint_status IN ('Open','Under Review')) AS open_complaints,
 (SELECT COUNT(*) FROM User_Complaint) AS all_complaints,
 (SELECT COUNT(*) FROM Food_Listing WHERE listing_status='Available') AS available_listings,
 (SELECT COUNT(*) FROM Collection_Request WHERE request_status='Pending') AS pending_requests,
 (SELECT COUNT(*) FROM Scheduled_Collection WHERE collection_status='Completed') AS completed_collections;
GO

-- 14) Platform report summary.
SELECT
 (SELECT COUNT(*) FROM User_Account) AS users,
 (SELECT COUNT(*) FROM Food_Provider) AS providers,
 (SELECT COUNT(*) FROM Recipient_Organization) AS recipients,
 (SELECT COUNT(*) FROM Food_Listing) AS listings,
 (SELECT COUNT(*) FROM Food_Listing WHERE listing_status='Removed') AS removed_listings,
 (SELECT COUNT(*) FROM Collection_Request) AS requests,
 (SELECT COUNT(*) FROM Collection_Request WHERE request_status='Pending') AS pending_requests,
 (SELECT COUNT(*) FROM Scheduled_Collection WHERE collection_status='Completed') AS completed_collections,
 (SELECT COUNT(*) FROM User_Complaint) AS complaints;
GO
