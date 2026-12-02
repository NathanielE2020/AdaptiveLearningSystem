/*
    Manual SQL Server schema extension for AdaptiveLearningSystem.
    Review the database name and back up your database before running this script.
    This file is never executed automatically by the application.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.Role', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.[Role]
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Role PRIMARY KEY,
        Name nvarchar(30) NOT NULL,
        Description nvarchar(250) NULL,
        CONSTRAINT UQ_Role_Name UNIQUE (Name)
    );
END;

IF OBJECT_ID(N'dbo.Topic', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Topic
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Topic PRIMARY KEY,
        Name nvarchar(200) NOT NULL,
        Description nvarchar(1000) NULL,
        CreatedAt datetime2 NOT NULL CONSTRAINT DF_Topic_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT UQ_Topic_Name UNIQUE (Name)
    );
END;

IF COL_LENGTH(N'dbo.UserProfile', N'RoleId') IS NULL
    ALTER TABLE dbo.UserProfile ADD RoleId int NULL;

IF COL_LENGTH(N'dbo.PdfDocument', N'Course') IS NULL
    ALTER TABLE dbo.PdfDocument ADD Course nvarchar(150) NOT NULL
        CONSTRAINT DF_PdfDocument_Course DEFAULT N'General';

IF COL_LENGTH(N'dbo.PdfDocument', N'Description') IS NULL
    ALTER TABLE dbo.PdfDocument ADD Description nvarchar(1000) NULL;

IF COL_LENGTH(N'dbo.PdfDocument', N'ExtractionMetadataJson') IS NULL
    ALTER TABLE dbo.PdfDocument ADD ExtractionMetadataJson nvarchar(max) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_PdfDocument_ExtractionMetadataJson')
    ALTER TABLE dbo.PdfDocument ADD CONSTRAINT CK_PdfDocument_ExtractionMetadataJson
        CHECK (ExtractionMetadataJson IS NULL OR ISJSON(ExtractionMetadataJson) = 1);

IF COL_LENGTH(N'dbo.UserProfile', N'SecurityStamp') IS NULL
    ALTER TABLE dbo.UserProfile ADD SecurityStamp nvarchar(36) NOT NULL
        CONSTRAINT DF_UserProfile_SecurityStamp DEFAULT CONVERT(nvarchar(36), NEWID());

IF COL_LENGTH(N'dbo.UserProfile', N'PasswordResetTokenHash') IS NULL
    ALTER TABLE dbo.UserProfile ADD PasswordResetTokenHash nvarchar(64) NULL;

IF COL_LENGTH(N'dbo.UserProfile', N'PasswordResetTokenExpiresAt') IS NULL
    ALTER TABLE dbo.UserProfile ADD PasswordResetTokenExpiresAt datetime2 NULL;

IF EXISTS
(
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.UserProfile')
      AND name = N'PasswordHash'
      AND (max_length < 1024 OR is_nullable = 1)
)
    ALTER TABLE dbo.UserProfile ALTER COLUMN PasswordHash nvarchar(512) NOT NULL;

IF COL_LENGTH(N'dbo.Question', N'TopicId') IS NULL
    ALTER TABLE dbo.Question ADD TopicId int NULL;

IF COL_LENGTH(N'dbo.QuizAttempt', N'CorrectAnswers') IS NULL
    ALTER TABLE dbo.QuizAttempt ADD CorrectAnswers int NOT NULL
        CONSTRAINT DF_QuizAttempt_CorrectAnswers DEFAULT 0;

IF COL_LENGTH(N'dbo.QuizAttempt', N'WrongAnswers') IS NULL
    ALTER TABLE dbo.QuizAttempt ADD WrongAnswers int NOT NULL
        CONSTRAINT DF_QuizAttempt_WrongAnswers DEFAULT 0;

UPDATE attempts
SET CorrectAnswers = totals.CorrectAnswers,
    WrongAnswers = totals.WrongAnswers
FROM dbo.QuizAttempt AS attempts
CROSS APPLY
(
    SELECT
        SUM(CASE WHEN answers.IsCorrect = 1 THEN 1 ELSE 0 END) AS CorrectAnswers,
        SUM(CASE WHEN answers.IsCorrect = 0 THEN 1 ELSE 0 END) AS WrongAnswers
    FROM dbo.StudentAnswer AS answers
    WHERE answers.QuizAttemptId = attempts.Id
) AS totals
WHERE totals.CorrectAnswers IS NOT NULL;

IF COL_LENGTH(N'dbo.Result', N'AverageScore') IS NULL
    ALTER TABLE dbo.Result ADD AverageScore decimal(5,2) NOT NULL
        CONSTRAINT DF_Result_AverageScore DEFAULT 0;

IF COL_LENGTH(N'dbo.Result', N'RecommendedDifficulty') IS NULL
    ALTER TABLE dbo.Result ADD RecommendedDifficulty nvarchar(30) NOT NULL
        CONSTRAINT DF_Result_RecommendedDifficulty DEFAULT N'Easy';

IF COL_LENGTH(N'dbo.Result', N'WeakTopics') IS NULL
    ALTER TABLE dbo.Result ADD WeakTopics nvarchar(1000) NULL;

IF COL_LENGTH(N'dbo.Result', N'StrongTopics') IS NULL
    ALTER TABLE dbo.Result ADD StrongTopics nvarchar(1000) NULL;

UPDATE results
SET AverageScore = history.AverageScore,
    RecommendedDifficulty = CASE
        WHEN history.AverageScore < 50 THEN N'Easy'
        WHEN history.AverageScore <= 80 THEN N'Medium'
        ELSE N'Hard'
    END
FROM dbo.Result AS results
INNER JOIN dbo.QuizAttempt AS currentAttempt ON currentAttempt.Id = results.QuizAttemptId
CROSS APPLY
(
    SELECT CAST(ROUND(AVG(previousAttempt.Percentage), 2) AS decimal(5,2)) AS AverageScore
    FROM dbo.QuizAttempt AS previousAttempt
    WHERE previousAttempt.StudentId = currentAttempt.StudentId
      AND previousAttempt.SubmittedAt <= currentAttempt.SubmittedAt
) AS history
WHERE history.AverageScore IS NOT NULL;

IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Name = N'Admin')
    INSERT INTO dbo.[Role] (Name, Description) VALUES (N'Admin', N'Manages learning content and reporting.');

IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Name = N'Student')
    INSERT INTO dbo.[Role] (Name, Description) VALUES (N'Student', N'Takes quizzes and tracks learning progress.');

UPDATE users
SET RoleId = roles.Id
FROM dbo.UserProfile AS users
INNER JOIN dbo.[Role] AS roles ON roles.Name = users.[Role]
WHERE users.RoleId IS NULL;

INSERT INTO dbo.Topic (Name)
SELECT DISTINCT questions.Topic
FROM dbo.Question AS questions
WHERE NULLIF(LTRIM(RTRIM(questions.Topic)), N'') IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM dbo.Topic AS topics WHERE topics.Name = questions.Topic);

UPDATE questions
SET TopicId = topics.Id
FROM dbo.Question AS questions
INNER JOIN dbo.Topic AS topics ON topics.Name = questions.Topic
WHERE questions.TopicId IS NULL;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_UserProfile_Role_RoleId')
BEGIN
    ALTER TABLE dbo.UserProfile WITH CHECK
        ADD CONSTRAINT FK_UserProfile_Role_RoleId
        FOREIGN KEY (RoleId) REFERENCES dbo.[Role](Id);
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Question_Topic_TopicId')
BEGIN
    ALTER TABLE dbo.Question WITH CHECK
        ADD CONSTRAINT FK_Question_Topic_TopicId
        FOREIGN KEY (TopicId) REFERENCES dbo.Topic(Id);
END;

IF OBJECT_ID(N'dbo.VideoLesson', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.VideoLesson
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_VideoLesson PRIMARY KEY,
        Title nvarchar(200) NOT NULL,
        Description nvarchar(1000) NULL,
        VideoUrl nvarchar(500) NOT NULL,
        DurationMinutes int NOT NULL CONSTRAINT DF_VideoLesson_DurationMinutes DEFAULT 0,
        IsPublished bit NOT NULL CONSTRAINT DF_VideoLesson_IsPublished DEFAULT 0,
        CreatedAt datetime2 NOT NULL CONSTRAINT DF_VideoLesson_CreatedAt DEFAULT SYSUTCDATETIME(),
        TopicId int NOT NULL,
        CreatedById int NOT NULL,
        PdfDocumentId int NULL,
        CONSTRAINT CK_VideoLesson_DurationMinutes CHECK (DurationMinutes BETWEEN 0 AND 1440),
        CONSTRAINT FK_VideoLesson_Topic_TopicId FOREIGN KEY (TopicId) REFERENCES dbo.Topic(Id),
        CONSTRAINT FK_VideoLesson_UserProfile_CreatedById FOREIGN KEY (CreatedById) REFERENCES dbo.UserProfile(Id),
        CONSTRAINT FK_VideoLesson_PdfDocument_PdfDocumentId FOREIGN KEY (PdfDocumentId) REFERENCES dbo.PdfDocument(Id)
    );
END;

IF COL_LENGTH(N'dbo.VideoLesson', N'PdfDocumentId') IS NULL
    ALTER TABLE dbo.VideoLesson ADD PdfDocumentId int NULL;
GO

/*
    Link earlier generated videos only when their generated title identifies
    exactly one PDF uploaded before the video was created. This also covers legacy
    records created before PDF ownership was enforced. Ambiguous records remain
    NULL instead of risking an incorrect relationship.
*/
;WITH VideoPdfCandidates AS
(
    SELECT
        videos.Id AS VideoLessonId,
        pdfs.Id AS PdfDocumentId,
        COUNT(*) OVER (PARTITION BY videos.Id) AS MatchCount
    FROM dbo.VideoLesson AS videos
    INNER JOIN dbo.PdfDocument AS pdfs
        ON videos.CreatedAt >= pdfs.UploadedAt
       AND
       (
           videos.Title =
               LEFT(LTRIM(RTRIM(pdfs.Title)), 187) + N' Video Lesson'
           OR
           (
               LEN(LTRIM(RTRIM(pdfs.Title))) <= 185
               AND LEFT(videos.Title, LEN(LTRIM(RTRIM(pdfs.Title))) + 2) =
                   LTRIM(RTRIM(pdfs.Title)) + N': '
               AND RIGHT(videos.Title, 13) = N' Video Lesson'
           )
       )
    WHERE videos.PdfDocumentId IS NULL
)
UPDATE videos
SET PdfDocumentId = candidates.PdfDocumentId
FROM dbo.VideoLesson AS videos
INNER JOIN VideoPdfCandidates AS candidates
    ON candidates.VideoLessonId = videos.Id
WHERE candidates.MatchCount = 1;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_VideoLesson_PdfDocument_PdfDocumentId')
BEGIN
    ALTER TABLE dbo.VideoLesson WITH CHECK
        ADD CONSTRAINT FK_VideoLesson_PdfDocument_PdfDocumentId
        FOREIGN KEY (PdfDocumentId) REFERENCES dbo.PdfDocument(Id);
END;

IF OBJECT_ID(N'dbo.UserProgress', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserProgress
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserProgress PRIMARY KEY,
        UserId int NOT NULL,
        TopicId int NOT NULL,
        VideoLessonId int NULL,
        CompletionPercentage decimal(5,2) NOT NULL CONSTRAINT DF_UserProgress_Percentage DEFAULT 0,
        Status nvarchar(30) NOT NULL CONSTRAINT DF_UserProgress_Status DEFAULT N'NotStarted',
        LastAccessedAt datetime2 NOT NULL CONSTRAINT DF_UserProgress_LastAccessedAt DEFAULT SYSUTCDATETIME(),
        CompletedAt datetime2 NULL,
        CONSTRAINT CK_UserProgress_Percentage CHECK (CompletionPercentage BETWEEN 0 AND 100),
        CONSTRAINT FK_UserProgress_UserProfile_UserId FOREIGN KEY (UserId) REFERENCES dbo.UserProfile(Id),
        CONSTRAINT FK_UserProgress_Topic_TopicId FOREIGN KEY (TopicId) REFERENCES dbo.Topic(Id),
        CONSTRAINT FK_UserProgress_VideoLesson_VideoLessonId FOREIGN KEY (VideoLessonId) REFERENCES dbo.VideoLesson(Id)
    );
END;

IF OBJECT_ID(N'dbo.ActivityLog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityLog
    (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ActivityLog PRIMARY KEY,
        UserId int NULL,
        Action nvarchar(100) NOT NULL,
        EntityName nvarchar(100) NULL,
        EntityId nvarchar(50) NULL,
        Details nvarchar(2000) NULL,
        IpAddress nvarchar(45) NULL,
        CreatedAt datetime2 NOT NULL CONSTRAINT DF_ActivityLog_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_ActivityLog_UserProfile_UserId FOREIGN KEY (UserId) REFERENCES dbo.UserProfile(Id)
    );
END;

IF OBJECT_ID(N'dbo.UserNotification', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserNotification
    (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserNotification PRIMARY KEY,
        UserId int NOT NULL,
        Title nvarchar(200) NOT NULL,
        Message nvarchar(2000) NOT NULL,
        Category nvarchar(30) NOT NULL CONSTRAINT DF_UserNotification_Category DEFAULT N'General',
        IsRead bit NOT NULL CONSTRAINT DF_UserNotification_IsRead DEFAULT 0,
        CreatedAt datetime2 NOT NULL CONSTRAINT DF_UserNotification_CreatedAt DEFAULT SYSUTCDATETIME(),
        ReadAt datetime2 NULL,
        CONSTRAINT FK_UserNotification_UserProfile_UserId
            FOREIGN KEY (UserId) REFERENCES dbo.UserProfile(Id)
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VideoLesson_TopicId_IsPublished' AND object_id = OBJECT_ID(N'dbo.VideoLesson'))
    CREATE INDEX IX_VideoLesson_TopicId_IsPublished ON dbo.VideoLesson(TopicId, IsPublished);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PdfDocument_Course' AND object_id = OBJECT_ID(N'dbo.PdfDocument'))
    CREATE INDEX IX_PdfDocument_Course ON dbo.PdfDocument(Course);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UserProfile_RoleId' AND object_id = OBJECT_ID(N'dbo.UserProfile'))
    CREATE INDEX IX_UserProfile_RoleId ON dbo.UserProfile(RoleId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Question_TopicId' AND object_id = OBJECT_ID(N'dbo.Question'))
    CREATE INDEX IX_Question_TopicId ON dbo.Question(TopicId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VideoLesson_CreatedById' AND object_id = OBJECT_ID(N'dbo.VideoLesson'))
    CREATE INDEX IX_VideoLesson_CreatedById ON dbo.VideoLesson(CreatedById);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VideoLesson_PdfDocumentId' AND object_id = OBJECT_ID(N'dbo.VideoLesson'))
    CREATE INDEX IX_VideoLesson_PdfDocumentId ON dbo.VideoLesson(PdfDocumentId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UserProgress_UserId_TopicId_VideoLessonId' AND object_id = OBJECT_ID(N'dbo.UserProgress'))
    CREATE INDEX IX_UserProgress_UserId_TopicId_VideoLessonId ON dbo.UserProgress(UserId, TopicId, VideoLessonId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UserProgress_TopicId' AND object_id = OBJECT_ID(N'dbo.UserProgress'))
    CREATE INDEX IX_UserProgress_TopicId ON dbo.UserProgress(TopicId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UserProgress_VideoLessonId' AND object_id = OBJECT_ID(N'dbo.UserProgress'))
    CREATE INDEX IX_UserProgress_VideoLessonId ON dbo.UserProgress(VideoLessonId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ActivityLog_CreatedAt' AND object_id = OBJECT_ID(N'dbo.ActivityLog'))
    CREATE INDEX IX_ActivityLog_CreatedAt ON dbo.ActivityLog(CreatedAt DESC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ActivityLog_UserId' AND object_id = OBJECT_ID(N'dbo.ActivityLog'))
    CREATE INDEX IX_ActivityLog_UserId ON dbo.ActivityLog(UserId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UserNotification_UserId_IsRead_CreatedAt' AND object_id = OBJECT_ID(N'dbo.UserNotification'))
    CREATE INDEX IX_UserNotification_UserId_IsRead_CreatedAt
        ON dbo.UserNotification(UserId, IsRead, CreatedAt);

COMMIT TRANSACTION;
