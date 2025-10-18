-- AgentAssist Database Schema
-- SQLite/SQL Server compatible DDL
-- Version: 1.0

-- Clients table
CREATE TABLE IF NOT EXISTS Clients (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name NVARCHAR(200) NOT NULL,
    Email NVARCHAR(255),
    Phone NVARCHAR(50),
    Address NVARCHAR(500),
    DateOfBirth DATE,
    Gender NVARCHAR(10),
    MaritalStatus NVARCHAR(20),
    Occupation NVARCHAR(100),
    AnnualIncome DECIMAL(18,2),
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);

-- Leads table
CREATE TABLE IF NOT EXISTS Leads (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name NVARCHAR(200) NOT NULL,
    Email NVARCHAR(255),
    Phone NVARCHAR(50),
    Source NVARCHAR(100),
    Status NVARCHAR(50) NOT NULL DEFAULT 'New',
    Priority NVARCHAR(20) NOT NULL DEFAULT 'Medium',
    Notes NVARCHAR(2000),
    InterestedProducts NVARCHAR(500),
    EstimatedValue DECIMAL(18,2),
    FollowUpDate DATETIME,
    ConvertedToClientId INTEGER,
    AssignedAgentId INTEGER,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (ConvertedToClientId) REFERENCES Clients(Id),
    FOREIGN KEY (AssignedAgentId) REFERENCES Agents(Id)
);

-- Agents table
CREATE TABLE IF NOT EXISTS Agents (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name NVARCHAR(200) NOT NULL,
    Email NVARCHAR(255) NOT NULL UNIQUE,
    Phone NVARCHAR(50),
    LicenseNumber NVARCHAR(100),
    Department NVARCHAR(100),
    Territory NVARCHAR(200),
    HireDate DATE,
    IsActive BOOLEAN NOT NULL DEFAULT 1,
    TelegramChatId BIGINT UNIQUE,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);

-- Quotes table
CREATE TABLE IF NOT EXISTS Quotes (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ClientId INTEGER NOT NULL,
    AgentId INTEGER NOT NULL,
    ProductType NVARCHAR(100) NOT NULL,
    CoverageAmount DECIMAL(18,2) NOT NULL,
    PremiumAmount DECIMAL(18,2) NOT NULL,
    Term INTEGER,
    IsSmoker BOOLEAN,
    Age INTEGER,
    Gender NVARCHAR(10),
    HealthStatus NVARCHAR(50),
    Beneficiaries NVARCHAR(1000),
    ValidUntil DATETIME,
    Status NVARCHAR(50) NOT NULL DEFAULT 'Draft',
    QuoteData NVARCHAR(4000), -- JSON blob for additional data
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (ClientId) REFERENCES Clients(Id),
    FOREIGN KEY (AgentId) REFERENCES Agents(Id)
);

-- Appointments table
CREATE TABLE IF NOT EXISTS Appointments (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ClientId INTEGER,
    LeadId INTEGER,
    AgentId INTEGER NOT NULL,
    Type NVARCHAR(100) NOT NULL,
    Title NVARCHAR(200) NOT NULL,
    Description NVARCHAR(1000),
    ScheduledDate DATETIME NOT NULL,
    Duration INTEGER NOT NULL DEFAULT 60, -- minutes
    Location NVARCHAR(300),
    Status NVARCHAR(50) NOT NULL DEFAULT 'Scheduled',
    ReminderSent BOOLEAN NOT NULL DEFAULT 0,
    Notes NVARCHAR(2000),
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (ClientId) REFERENCES Clients(Id),
    FOREIGN KEY (LeadId) REFERENCES Leads(Id),
    FOREIGN KEY (AgentId) REFERENCES Agents(Id)
);

-- Claims table
CREATE TABLE IF NOT EXISTS Claims (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    PolicyId INTEGER NOT NULL,
    ClientId INTEGER NOT NULL,
    AgentId INTEGER,
    ClaimNumber NVARCHAR(100) NOT NULL UNIQUE,
    Type NVARCHAR(100) NOT NULL,
    Amount DECIMAL(18,2) NOT NULL,
    Status NVARCHAR(50) NOT NULL DEFAULT 'Submitted',
    DateOfLoss DATETIME,
    DateSubmitted DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    Description NVARCHAR(2000),
    Documents NVARCHAR(1000), -- JSON array of document paths
    ProcessingNotes NVARCHAR(2000),
    EstimatedSettlementDate DATETIME,
    SettlementAmount DECIMAL(18,2),
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (PolicyId) REFERENCES Policies(Id),
    FOREIGN KEY (ClientId) REFERENCES Clients(Id),
    FOREIGN KEY (AgentId) REFERENCES Agents(Id)
);

-- Policies table
CREATE TABLE IF NOT EXISTS Policies (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    PolicyNumber NVARCHAR(100) NOT NULL UNIQUE,
    ClientId INTEGER NOT NULL,
    AgentId INTEGER NOT NULL,
    QuoteId INTEGER,
    ProductType NVARCHAR(100) NOT NULL,
    CoverageAmount DECIMAL(18,2) NOT NULL,
    PremiumAmount DECIMAL(18,2) NOT NULL,
    PaymentFrequency NVARCHAR(20) NOT NULL DEFAULT 'Monthly',
    StartDate DATETIME NOT NULL,
    EndDate DATETIME,
    Status NVARCHAR(50) NOT NULL DEFAULT 'Active',
    Beneficiaries NVARCHAR(1000),
    PolicyData NVARCHAR(4000), -- JSON blob for additional policy details
    NextRenewalDate DATETIME,
    LastPaymentDate DATETIME,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (ClientId) REFERENCES Clients(Id),
    FOREIGN KEY (AgentId) REFERENCES Agents(Id),
    FOREIGN KEY (QuoteId) REFERENCES Quotes(Id)
);

-- User conversations for bot state management
CREATE TABLE IF NOT EXISTS UserConversations (
    ChatId BIGINT PRIMARY KEY,
    ConversationType NVARCHAR(100),
    Step INTEGER NOT NULL DEFAULT 0,
    Data NVARCHAR(4000), -- JSON blob for conversation state
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);

-- Add any SQL Server specific modifications
-- IF @@VERSION LIKE '%Microsoft%'
-- BEGIN
--     -- SQL Server specific alterations
--     ALTER TABLE Clients ALTER COLUMN Id BIGINT IDENTITY(1,1) NOT NULL;
--     -- ... other SQL Server specific changes
-- END