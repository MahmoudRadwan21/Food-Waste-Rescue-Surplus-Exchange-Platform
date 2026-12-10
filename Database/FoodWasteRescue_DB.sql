IF DB_ID(N'FoodWasteRescue') IS NULL
    CREATE DATABASE FoodWasteRescue;
GO
USE FoodWasteRescue;
GO

CREATE TABLE User_Account (
    user_id          INT IDENTITY(1,1) NOT NULL,
    username         NVARCHAR(50)  NOT NULL,
    email            NVARCHAR(120) NOT NULL,
    password_hash    VARCHAR(128)  NOT NULL,
    account_status   VARCHAR(10)   NOT NULL CONSTRAINT DF_UA_status  DEFAULT 'Pending',
    created_at       DATETIME2(0)  NOT NULL CONSTRAINT DF_UA_created DEFAULT SYSDATETIME(),
    phone            VARCHAR(25)   NULL,
    otp_code         VARCHAR(64)   NULL,
    otp_expiry       DATETIME2(0)  NULL,
    is_2fa_verified  BIT           NOT NULL CONSTRAINT DF_UA_2fa DEFAULT 0,
    decision         VARCHAR(10)   NULL,
    decision_date    DATETIME2(0)  NULL,
    approved_by      INT           NULL,
    CONSTRAINT PK_User_Account PRIMARY KEY (user_id),
    CONSTRAINT UQ_UA_username  UNIQUE (username),
    CONSTRAINT UQ_UA_email     UNIQUE (email),
    CONSTRAINT CK_UA_status    CHECK (account_status IN ('Pending','Active','Suspended','Rejected')),
    CONSTRAINT CK_UA_decision  CHECK (decision IN ('Approved','Rejected')),
    CONSTRAINT CK_UA_decision_pair CHECK (
        (decision IS NULL AND decision_date IS NULL) OR
        (decision IS NOT NULL AND decision_date IS NOT NULL))
);
GO

CREATE TABLE Administrator (
    user_id     INT           NOT NULL,
    full_name   NVARCHAR(100) NOT NULL,
    created_by  INT           NULL,
    CONSTRAINT PK_Administrator PRIMARY KEY (user_id),
    CONSTRAINT FK_Admin_User    FOREIGN KEY (user_id) REFERENCES User_Account(user_id),
    CONSTRAINT FK_Admin_Creator FOREIGN KEY (created_by) REFERENCES Administrator(user_id)
);
GO

ALTER TABLE User_Account
    ADD CONSTRAINT FK_UA_ApprovedBy FOREIGN KEY (approved_by) REFERENCES Administrator(user_id);
GO

CREATE TABLE Food_Provider (
    user_id         INT           NOT NULL,
    business_name   NVARCHAR(100) NOT NULL,
    business_type   VARCHAR(20)   NOT NULL,
    license_number  VARCHAR(60)   NOT NULL,
    description     NVARCHAR(500) NULL,
    CONSTRAINT PK_Food_Provider PRIMARY KEY (user_id),
    CONSTRAINT FK_Provider_User FOREIGN KEY (user_id) REFERENCES User_Account(user_id),
    CONSTRAINT UQ_Provider_License UNIQUE (license_number),
    CONSTRAINT CK_Provider_type CHECK (business_type IN ('Restaurant','Supermarket','Bakery','Other'))
);
GO

CREATE TABLE Recipient_Organization (
    user_id               INT           NOT NULL,
    organization_name     NVARCHAR(120) NOT NULL,
    registration_number   VARCHAR(60)   NOT NULL,
    organization_type     VARCHAR(30)   NOT NULL,
    contact_person        NVARCHAR(100) NOT NULL,
    capacity_description  NVARCHAR(500) NULL,
    CONSTRAINT PK_Recipient_Organization PRIMARY KEY (user_id),
    CONSTRAINT FK_Recipient_User FOREIGN KEY (user_id) REFERENCES User_Account(user_id),
    CONSTRAINT UQ_Recipient_Reg UNIQUE (registration_number),
    CONSTRAINT CK_Recipient_type CHECK (organization_type IN ('Charity','Food Bank','Community Organization'))
);
GO

CREATE TABLE Food_Category (
    category_id    INT IDENTITY(1,1) NOT NULL,
    category_name  NVARCHAR(80)  NOT NULL,
    description    NVARCHAR(255) NULL,
    CONSTRAINT PK_Food_Category PRIMARY KEY (category_id),
    CONSTRAINT UQ_Category_name UNIQUE (category_name)
);
GO

CREATE TABLE Pickup_Location (
    location_id    INT IDENTITY(1,1) NOT NULL,
    location_name  NVARCHAR(100) NOT NULL,
    street         NVARCHAR(150) NOT NULL,
    area           NVARCHAR(80) NOT NULL,
    city           NVARCHAR(80) NOT NULL,
    access_notes   NVARCHAR(255) NULL,
    provider_id    INT           NOT NULL,
    CONSTRAINT PK_Pickup_Location PRIMARY KEY (location_id),
    CONSTRAINT FK_Location_Provider FOREIGN KEY (provider_id) REFERENCES Food_Provider(user_id)
);
GO

CREATE TABLE Food_Listing (
    listing_id           INT IDENTITY(1,1) NOT NULL,
    title                NVARCHAR(150) NOT NULL,
    description          NVARCHAR(500) NULL,
    listing_status       VARCHAR(10)   NOT NULL CONSTRAINT DF_FL_status  DEFAULT 'Available',
    pickup_window_start  DATETIME2(0)  NOT NULL,
    pickup_window_end    DATETIME2(0)  NOT NULL,
    expiry_date          DATETIME2(0)  NOT NULL,
    storage_conditions   VARCHAR(20)   NOT NULL,
    created_at           DATETIME2(0)  NOT NULL CONSTRAINT DF_FL_created DEFAULT SYSDATETIME(),
    provider_id          INT           NOT NULL,
    location_id          INT           NOT NULL,
    removed_by           INT           NULL,
    removal_reason       NVARCHAR(255) NULL,
    removal_date         DATETIME2(0)  NULL,
    CONSTRAINT PK_Food_Listing PRIMARY KEY (listing_id),
    CONSTRAINT FK_Listing_Provider FOREIGN KEY (provider_id) REFERENCES Food_Provider(user_id),
    CONSTRAINT FK_Listing_Location FOREIGN KEY (location_id) REFERENCES Pickup_Location(location_id),
    CONSTRAINT FK_Listing_RemovedBy FOREIGN KEY (removed_by) REFERENCES Administrator(user_id),
    CONSTRAINT CK_Listing_status CHECK (listing_status IN ('Available','Reserved','Collected','Expired','Removed')),
    CONSTRAINT CK_Listing_storage CHECK (storage_conditions IN ('Room temperature','Refrigerated','Frozen')),
    CONSTRAINT CK_Listing_window CHECK (pickup_window_end > pickup_window_start),
    CONSTRAINT CK_Listing_removal CHECK (
        (removed_by IS NULL AND removal_reason IS NULL AND removal_date IS NULL) OR
        (removed_by IS NOT NULL AND removal_reason IS NOT NULL AND removal_date IS NOT NULL))
);
GO

CREATE TABLE Listing_Food_Item (
    listing_id      INT           NOT NULL,
    item_no         INT           NOT NULL,
    item_name       NVARCHAR(120) NOT NULL,
    quantity        DECIMAL(10,2) NOT NULL,
    unit            VARCHAR(10)   NOT NULL,
    allergen_notes  NVARCHAR(255) NULL,
    category_id     INT           NOT NULL,
    CONSTRAINT PK_Listing_Food_Item PRIMARY KEY (listing_id, item_no),
    CONSTRAINT FK_Item_Listing FOREIGN KEY (listing_id) REFERENCES Food_Listing(listing_id) ON DELETE CASCADE,
    CONSTRAINT FK_Item_Category FOREIGN KEY (category_id) REFERENCES Food_Category(category_id),
    CONSTRAINT CK_Item_quantity CHECK (quantity > 0),
    CONSTRAINT CK_Item_unit CHECK (unit IN ('kg','piece','box','liter','meal'))
);
GO

CREATE TABLE Collection_Request (
    request_id      INT IDENTITY(1,1) NOT NULL,
    request_date    DATETIME2(0)  NOT NULL CONSTRAINT DF_CR_date   DEFAULT SYSDATETIME(),
    request_status  VARCHAR(10)   NOT NULL CONSTRAINT DF_CR_status DEFAULT 'Pending',
    message         NVARCHAR(500) NULL,
    recipient_id    INT           NOT NULL,
    listing_id      INT           NOT NULL,
    CONSTRAINT PK_Collection_Request PRIMARY KEY (request_id),
    CONSTRAINT FK_Request_Recipient FOREIGN KEY (recipient_id) REFERENCES Recipient_Organization(user_id),
    CONSTRAINT FK_Request_Listing FOREIGN KEY (listing_id) REFERENCES Food_Listing(listing_id),
    CONSTRAINT CK_Request_status CHECK (request_status IN ('Pending','Accepted','Rejected','Cancelled'))
);
GO


CREATE UNIQUE INDEX UX_Request_OneAccepted
    ON Collection_Request(listing_id) WHERE request_status = 'Accepted';
CREATE UNIQUE INDEX UX_Request_OneActivePerRecipient
    ON Collection_Request(recipient_id, listing_id) WHERE request_status IN ('Pending','Accepted');
GO

CREATE TABLE Request_Status_Log (
    request_id  INT           NOT NULL,
    log_no      INT           NOT NULL,
    new_status  VARCHAR(10)   NOT NULL,
    changed_at  DATETIME2(0)  NOT NULL CONSTRAINT DF_RSL_changed DEFAULT SYSDATETIME(),
    note        NVARCHAR(255) NULL,
    CONSTRAINT PK_Request_Status_Log PRIMARY KEY (request_id, log_no),
    CONSTRAINT FK_Log_Request FOREIGN KEY (request_id) REFERENCES Collection_Request(request_id) ON DELETE CASCADE,
    CONSTRAINT CK_Log_status CHECK (new_status IN ('Pending','Accepted','Rejected','Cancelled'))
);
GO

CREATE TABLE Scheduled_Collection (
    collection_id           INT IDENTITY(1,1) NOT NULL,
    scheduled_time          DATETIME2(0) NOT NULL,
    collection_status       VARCHAR(10)  NOT NULL CONSTRAINT DF_SC_status DEFAULT 'Scheduled',
    provider_confirmed_at   DATETIME2(0) NULL,
    recipient_confirmed_at  DATETIME2(0) NULL,
    request_id              INT          NOT NULL,
    CONSTRAINT PK_Scheduled_Collection PRIMARY KEY (collection_id),
    CONSTRAINT FK_Collection_Request FOREIGN KEY (request_id) REFERENCES Collection_Request(request_id),
    CONSTRAINT UQ_Collection_Request UNIQUE (request_id),
    CONSTRAINT CK_Collection_status CHECK (collection_status IN ('Scheduled','Completed','Missed'))
);
GO

CREATE TABLE Collection_Feedback (
    feedback_id    INT IDENTITY(1,1) NOT NULL,
    rating         INT           NOT NULL,
    comment        NVARCHAR(500) NULL,
    feedback_date  DATETIME2(0)  NOT NULL CONSTRAINT DF_CF_date DEFAULT SYSDATETIME(),
    collection_id  INT           NOT NULL,
    CONSTRAINT PK_Collection_Feedback PRIMARY KEY (feedback_id),
    CONSTRAINT FK_Feedback_Collection FOREIGN KEY (collection_id) REFERENCES Scheduled_Collection(collection_id),
    CONSTRAINT UQ_Feedback_Collection UNIQUE (collection_id),
    CONSTRAINT CK_Feedback_rating CHECK (rating BETWEEN 1 AND 5)
);
GO

CREATE TABLE User_Notification (
    notification_id    INT IDENTITY(1,1) NOT NULL,
    notification_type  VARCHAR(30)   NOT NULL,
    message            NVARCHAR(500) NOT NULL,
    created_at         DATETIME2(0)  NOT NULL CONSTRAINT DF_UN_created DEFAULT SYSDATETIME(),
    is_read            BIT           NOT NULL CONSTRAINT DF_UN_read DEFAULT 0,
    user_id            INT           NOT NULL,
    CONSTRAINT PK_User_Notification PRIMARY KEY (notification_id),
    CONSTRAINT FK_Notification_User FOREIGN KEY (user_id) REFERENCES User_Account(user_id),
    CONSTRAINT CK_Notification_type CHECK (notification_type IN
        ('Request Received','Request Accepted','Request Rejected','Account Approved','Complaint Update'))
);
GO

CREATE TABLE User_Complaint (
    complaint_id      INT IDENTITY(1,1) NOT NULL,
    subject           NVARCHAR(150)  NOT NULL,
    description       NVARCHAR(1000) NOT NULL,
    complaint_date    DATETIME2(0)   NOT NULL CONSTRAINT DF_UC_date   DEFAULT SYSDATETIME(),
    complaint_status  VARCHAR(15)    NOT NULL CONSTRAINT DF_UC_status DEFAULT 'Open',
    filed_by          INT            NOT NULL,
    listing_id        INT            NULL,
    collection_id     INT            NULL,
    reported_user_id  INT            NULL,
    resolved_by       INT            NULL,
    resolution_note   NVARCHAR(500)  NULL,
    resolved_date     DATETIME2(0)   NULL,
    CONSTRAINT PK_User_Complaint PRIMARY KEY (complaint_id),
    CONSTRAINT FK_Complaint_FiledBy  FOREIGN KEY (filed_by) REFERENCES User_Account(user_id),
    CONSTRAINT FK_Complaint_Listing  FOREIGN KEY (listing_id) REFERENCES Food_Listing(listing_id),
    CONSTRAINT FK_Complaint_Collection FOREIGN KEY (collection_id) REFERENCES Scheduled_Collection(collection_id),
    CONSTRAINT FK_Complaint_Target   FOREIGN KEY (reported_user_id) REFERENCES User_Account(user_id),
    CONSTRAINT FK_Complaint_ResolvedBy FOREIGN KEY (resolved_by) REFERENCES Administrator(user_id),
    CONSTRAINT CK_Complaint_status CHECK (complaint_status IN ('Open','Under Review','Resolved','Dismissed')),
    
    CONSTRAINT CK_Complaint_one_target CHECK (
        (CASE WHEN listing_id    IS NULL THEN 0 ELSE 1 END) +
        (CASE WHEN collection_id IS NULL THEN 0 ELSE 1 END) +
        (CASE WHEN reported_user_id IS NULL THEN 0 ELSE 1 END) = 1),
    CONSTRAINT CK_Complaint_not_self CHECK (reported_user_id IS NULL OR reported_user_id <> filed_by)
);
GO

GO

SELECT u.user_id, u.username, u.email, u.account_status, LEN(u.password_hash) AS hash_length, a.full_name
FROM User_Account u
JOIN Administrator a ON a.user_id = u.user_id;