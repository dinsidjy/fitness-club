/*
  FITNESS CLUB — SQL Server setup script
  Execute in database user48_db (not in master).
  All project tables are prefixed with 3 to avoid conflicts with existing coursework databases.
*/
SET NOCOUNT ON;
GO

IF OBJECT_ID('dbo.[3Attendance]','U') IS NOT NULL DROP TABLE dbo.[3Attendance];
IF OBJECT_ID('dbo.[3Payments]','U') IS NOT NULL DROP TABLE dbo.[3Payments];
IF OBJECT_ID('dbo.[3Bookings]','U') IS NOT NULL DROP TABLE dbo.[3Bookings];
IF OBJECT_ID('dbo.[3ClientMemberships]','U') IS NOT NULL DROP TABLE dbo.[3ClientMemberships];
IF OBJECT_ID('dbo.[3Users]','U') IS NOT NULL DROP TABLE dbo.[3Users];
IF OBJECT_ID('dbo.[3FitnessClasses]','U') IS NOT NULL DROP TABLE dbo.[3FitnessClasses];
IF OBJECT_ID('dbo.[3MembershipTypes]','U') IS NOT NULL DROP TABLE dbo.[3MembershipTypes];
IF OBJECT_ID('dbo.[3Trainers]','U') IS NOT NULL DROP TABLE dbo.[3Trainers];
IF OBJECT_ID('dbo.[3Clients]','U') IS NOT NULL DROP TABLE dbo.[3Clients];
GO

CREATE TABLE dbo.[3Clients](
    ClientId INT IDENTITY(1,1) CONSTRAINT PK_3Clients PRIMARY KEY,
    FullName NVARCHAR(120) NOT NULL,
    Phone NVARCHAR(25) NOT NULL,
    BirthDate DATE NOT NULL,
    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_3Clients_Created DEFAULT SYSDATETIME(),
    IsActive BIT NOT NULL CONSTRAINT DF_3Clients_Active DEFAULT 1
);
CREATE TABLE dbo.[3Trainers](
    TrainerId INT IDENTITY(1,1) CONSTRAINT PK_3Trainers PRIMARY KEY,
    FullName NVARCHAR(120) NOT NULL,
    Specialization NVARCHAR(100) NOT NULL,
    Phone NVARCHAR(25) NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_3Trainers_Active DEFAULT 1
);
CREATE TABLE dbo.[3MembershipTypes](
    MembershipTypeId INT IDENTITY(1,1) CONSTRAINT PK_3MembershipTypes PRIMARY KEY,
    TypeName NVARCHAR(80) NOT NULL UNIQUE,
    DurationDays INT NOT NULL CHECK(DurationDays>0),
    Price DECIMAL(10,2) NOT NULL CHECK(Price>=0),
    VisitsLimit INT NULL,
    Description NVARCHAR(250) NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_3MembershipTypes_Active DEFAULT 1
);
CREATE TABLE dbo.[3FitnessClasses](
    ClassId INT IDENTITY(1,1) CONSTRAINT PK_3FitnessClasses PRIMARY KEY,
    ClassName NVARCHAR(100) NOT NULL,
    TrainerId INT NOT NULL,
    WeekDay NVARCHAR(20) NOT NULL,
    StartTime TIME NOT NULL,
    Capacity INT NOT NULL CHECK(Capacity BETWEEN 1 AND 100),
    IsActive BIT NOT NULL CONSTRAINT DF_3FitnessClasses_Active DEFAULT 1,
    CONSTRAINT FK_3Classes_Trainer FOREIGN KEY(TrainerId) REFERENCES dbo.[3Trainers](TrainerId)
);
CREATE TABLE dbo.[3ClientMemberships](
    ClientMembershipId INT IDENTITY(1,1) CONSTRAINT PK_3ClientMemberships PRIMARY KEY,
    ClientId INT NOT NULL,
    MembershipTypeId INT NOT NULL,
    StartDate DATE NOT NULL,
    EndDate DATE NOT NULL,
    Status NVARCHAR(20) NOT NULL DEFAULT N'Активен',
    CONSTRAINT CK_3Membership_Date CHECK(EndDate>=StartDate),
    CONSTRAINT FK_3ClientMemberships_Client FOREIGN KEY(ClientId) REFERENCES dbo.[3Clients](ClientId),
    CONSTRAINT FK_3ClientMemberships_Type FOREIGN KEY(MembershipTypeId) REFERENCES dbo.[3MembershipTypes](MembershipTypeId)
);
CREATE TABLE dbo.[3Bookings](
    BookingId INT IDENTITY(1,1) CONSTRAINT PK_3Bookings PRIMARY KEY,
    ClientId INT NOT NULL,
    ClassId INT NOT NULL,
    BookingDate DATE NOT NULL,
    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_3Bookings_Status DEFAULT N'Записан',
    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_3Bookings_Created DEFAULT SYSDATETIME(),
    CONSTRAINT FK_3Bookings_Client FOREIGN KEY(ClientId) REFERENCES dbo.[3Clients](ClientId),
    CONSTRAINT FK_3Bookings_Class FOREIGN KEY(ClassId) REFERENCES dbo.[3FitnessClasses](ClassId),
    CONSTRAINT UQ_3Bookings_Client_Class_Date UNIQUE(ClientId,ClassId,BookingDate)
);
CREATE TABLE dbo.[3Attendance](
    AttendanceId INT IDENTITY(1,1) CONSTRAINT PK_3Attendance PRIMARY KEY,
    BookingId INT NOT NULL UNIQUE,
    IsPresent BIT NOT NULL,
    MarkedAt DATETIME2 NULL,
    MarkedByUserId INT NULL,
    CONSTRAINT FK_3Attendance_Booking FOREIGN KEY(BookingId) REFERENCES dbo.[3Bookings](BookingId)
);
CREATE TABLE dbo.[3Payments](
    PaymentId INT IDENTITY(1,1) CONSTRAINT PK_3Payments PRIMARY KEY,
    ClientMembershipId INT NOT NULL,
    Amount DECIMAL(10,2) NOT NULL CHECK(Amount>0),
    PaymentDate DATETIME2 NOT NULL CONSTRAINT DF_3Payments_Date DEFAULT SYSDATETIME(),
    PaymentMethod NVARCHAR(30) NOT NULL,
    Notes NVARCHAR(250) NULL,
    CONSTRAINT FK_3Payments_Membership FOREIGN KEY(ClientMembershipId) REFERENCES dbo.[3ClientMemberships](ClientMembershipId)
);
CREATE TABLE dbo.[3Users](
    UserId INT IDENTITY(1,1) CONSTRAINT PK_3Users PRIMARY KEY,
    LoginName NVARCHAR(40) NOT NULL UNIQUE,
    PasswordSalt NVARCHAR(100) NOT NULL,
    PasswordHash NVARCHAR(200) NOT NULL,
    UserRole NVARCHAR(15) NOT NULL CHECK(UserRole IN('Admin','Trainer','Client')),
    ClientId INT NULL,
    TrainerId INT NULL,
    DisplayName NVARCHAR(120) NOT NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_3Users_Active DEFAULT 1,
    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_3Users_Created DEFAULT SYSDATETIME(),
    CONSTRAINT FK_3Users_Client FOREIGN KEY(ClientId) REFERENCES dbo.[3Clients](ClientId),
    CONSTRAINT FK_3Users_Trainer FOREIGN KEY(TrainerId) REFERENCES dbo.[3Trainers](TrainerId),
    CONSTRAINT CK_3Users_RoleLink CHECK
       ((UserRole='Admin' AND ClientId IS NULL AND TrainerId IS NULL) OR
        (UserRole='Trainer' AND TrainerId IS NOT NULL AND ClientId IS NULL) OR
        (UserRole='Client' AND ClientId IS NOT NULL AND TrainerId IS NULL))
);
GO

/* Demo data */
INSERT dbo.[3Clients](FullName,Phone,BirthDate) VALUES
(N'Мария Иванова',N'+7 (901) 111-22-33','2002-05-18'),
(N'Алексей Петров',N'+7 (901) 222-33-44','1998-09-11'),
(N'Екатерина Смирнова',N'+7 (901) 333-44-55','2000-02-25'),
(N'Дмитрий Волков',N'+7 (901) 444-55-66','1995-12-03'),
(N'Ольга Соколова',N'+7 (901) 555-66-77','2003-07-14'),
(N'Полина Кузнецова',N'+7 (901) 666-77-88','1999-03-29'),
(N'Илья Морозов',N'+7 (901) 777-88-99','1997-08-06'),
(N'Анна Попова',N'+7 (901) 888-99-00','2001-11-20');
INSERT dbo.[3Trainers](FullName,Specialization,Phone) VALUES
(N'Анна Смирнова',N'Йога, растяжка',N'+7 (902) 100-20-30'),
(N'Максим Орлов',N'Силовые тренировки',N'+7 (902) 200-30-40'),
(N'Елена Васильева',N'Пилатес, функциональный тренинг',N'+7 (902) 300-40-50'),
(N'Игорь Павлов',N'Кардио, бокс',N'+7 (902) 400-50-60');
INSERT dbo.[3MembershipTypes](TypeName,DurationDays,Price,VisitsLimit,Description) VALUES
(N'Старт — 1 месяц',30,2500,12,N'12 посещений в течение 30 дней'),
(N'Безлимит — 1 месяц',30,3900,NULL,N'Неограниченное посещение зала'),
(N'Безлимит — 3 месяца',90,9900,NULL,N'Три месяца без ограничений'),
(N'Персональный пакет',30,6500,8,N'8 персональных тренировок'),
(N'Дневной',30,1800,12,N'Посещение с 08:00 до 16:00');
INSERT dbo.[3FitnessClasses](ClassName,TrainerId,WeekDay,StartTime,Capacity) VALUES
(N'Йога',1,N'Понедельник','09:00',14),
(N'Йога',1,N'Среда','18:30',14),
(N'Силовая тренировка',2,N'Вторник','19:00',12),
(N'Функциональный тренинг',3,N'Четверг','18:00',16),
(N'Пилатес',3,N'Пятница','10:00',12),
(N'Бокс',4,N'Суббота','12:00',10),
(N'Растяжка',1,N'Воскресенье','11:00',14),
(N'Кардио',4,N'Среда','08:00',15);
INSERT dbo.[3ClientMemberships](ClientId,MembershipTypeId,StartDate,EndDate,Status) VALUES
(1,2,DATEADD(day,-5,CAST(GETDATE() AS date)),DATEADD(day,25,CAST(GETDATE() AS date)),N'Активен'),
(2,1,DATEADD(day,-15,CAST(GETDATE() AS date)),DATEADD(day,15,CAST(GETDATE() AS date)),N'Активен'),
(3,3,DATEADD(day,-30,CAST(GETDATE() AS date)),DATEADD(day,60,CAST(GETDATE() AS date)),N'Активен'),
(4,4,DATEADD(day,-10,CAST(GETDATE() AS date)),DATEADD(day,20,CAST(GETDATE() AS date)),N'Активен'),
(5,5,DATEADD(day,-45,CAST(GETDATE() AS date)),DATEADD(day,-15,CAST(GETDATE() AS date)),N'Истек'),
(6,2,CAST(GETDATE() AS date),DATEADD(day,30,CAST(GETDATE() AS date)),N'Активен');
INSERT dbo.[3Bookings](ClientId,ClassId,BookingDate,Status) VALUES
(1,1,CAST(GETDATE() AS date),N'Записан'),
(2,3,CAST(GETDATE() AS date),N'Записан'),
(3,4,CAST(GETDATE() AS date),N'Записан'),
(4,6,DATEADD(day,1,CAST(GETDATE() AS date)),N'Записан'),
(5,2,DATEADD(day,1,CAST(GETDATE() AS date)),N'Записан'),
(6,5,DATEADD(day,2,CAST(GETDATE() AS date)),N'Записан'),
(7,7,DATEADD(day,3,CAST(GETDATE() AS date)),N'Записан'),
(8,8,DATEADD(day,4,CAST(GETDATE() AS date)),N'Записан');
INSERT dbo.[3Attendance](BookingId,IsPresent,MarkedAt) VALUES
(1,1,SYSDATETIME()),(2,0,SYSDATETIME());
INSERT dbo.[3Payments](ClientMembershipId,Amount,PaymentDate,PaymentMethod,Notes) VALUES
(1,3900,DATEADD(day,-5,SYSDATETIME()),N'Карта',N'Оплата безлимитного абонемента'),
(2,2500,DATEADD(day,-15,SYSDATETIME()),N'Наличные',N'Стартовый абонемент'),
(3,9900,DATEADD(day,-30,SYSDATETIME()),N'Перевод',N'Абонемент на три месяца'),
(4,6500,DATEADD(day,-10,SYSDATETIME()),N'Карта',N'Персональные тренировки'),
(6,3900,SYSDATETIME(),N'Карта',N'Продление абонемента');
GO

/* Sample accounts are created by the application on first successful connection:
   admin / Admin2026!
   trainer1 / Trainer2026!
   client1 / Client2026!
   Password hashes use a per-user salt and PBKDF2 and are not stored as plain text.
*/
SELECT N'Fitness Club tables and sample data installed.' AS SetupStatus;
GO
