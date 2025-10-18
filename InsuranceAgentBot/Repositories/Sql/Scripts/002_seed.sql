-- Sample/Mock Data for AgentAssist
-- Insert test data for development and testing

-- Insert sample agents
INSERT OR IGNORE INTO Agents (Id, Name, Email, Phone, LicenseNumber, Department, Territory, HireDate, IsActive, TelegramChatId) VALUES
(1, 'John Smith', 'john.smith@agentassist.com', '+1-555-0101', 'LIC001', 'Life Insurance', 'North Region', '2023-01-15', 1, 1074298543),
(2, 'Sarah Johnson', 'sarah.johnson@agentassist.com', '+1-555-0102', 'LIC002', 'Auto Insurance', 'South Region', '2023-02-20', 1, 170461838),
(3, 'Mike Wilson', 'mike.wilson@agentassist.com', '+1-555-0103', 'LIC003', 'Health Insurance', 'East Region', '2023-03-10', 1, NULL);

-- Insert sample clients
INSERT OR IGNORE INTO Clients (Id, Name, Email, Phone, Address, DateOfBirth, Gender, MaritalStatus, Occupation, AnnualIncome) VALUES
(1, 'Alice Brown', 'alice.brown@email.com', '+1-555-1001', '123 Main St, Anytown, USA', '1985-05-15', 'Female', 'Married', 'Software Engineer', 85000.00),
(2, 'Bob Davis', 'bob.davis@email.com', '+1-555-1002', '456 Oak Ave, Another City, USA', '1978-12-03', 'Male', 'Single', 'Teacher', 55000.00),
(3, 'Carol White', 'carol.white@email.com', '+1-555-1003', '789 Pine Rd, Somewhere, USA', '1990-08-22', 'Female', 'Married', 'Nurse', 68000.00),
(4, 'David Lee', 'david.lee@email.com', '+1-555-1004', '321 Elm St, Nowhere, USA', '1982-11-07', 'Male', 'Divorced', 'Manager', 95000.00);

-- Insert sample leads
INSERT OR IGNORE INTO Leads (Id, Name, Email, Phone, Source, Status, Priority, Notes, InterestedProducts, EstimatedValue, FollowUpDate, AssignedAgentId) VALUES
(1, 'Emma Green', 'emma.green@email.com', '+1-555-2001', 'Website', 'New', 'High', 'Interested in life insurance for new family', 'Life Insurance', 250000.00, '2025-10-20 10:00:00', 1),
(2, 'Frank Miller', NULL, '+1-555-2002', 'Referral', 'Contacted', 'Medium', 'Looking for auto insurance quotes', 'Auto Insurance', 15000.00, '2025-10-22 14:00:00', 2),
(3, 'Grace Taylor', 'grace.taylor@email.com', NULL, 'Social Media', 'New', 'Low', 'General inquiry about health insurance', 'Health Insurance', 8000.00, '2025-10-25 09:00:00', 3),
(4, 'Henry Adams', 'henry.adams@email.com', '+1-555-2004', 'Cold Call', 'Qualified', 'High', 'Business owner needing comprehensive coverage', 'Life, Auto, Business', 500000.00, '2025-10-19 15:30:00', 1);

-- Insert sample quotes
INSERT OR IGNORE INTO Quotes (Id, ClientId, AgentId, ProductType, CoverageAmount, PremiumAmount, Term, IsSmoker, Age, Gender, HealthStatus, ValidUntil, Status) VALUES
(1, 1, 1, 'Term Life', 250000.00, 45.50, 20, 0, 40, 'Female', 'Excellent', '2025-11-18 23:59:59', 'Active'),
(2, 2, 1, 'Whole Life', 100000.00, 125.75, NULL, 1, 47, 'Male', 'Good', '2025-11-15 23:59:59', 'Active'),
(3, 3, 1, 'Term Life', 300000.00, 38.25, 30, 0, 35, 'Female', 'Excellent', '2025-12-01 23:59:59', 'Draft'),
(4, 4, 1, 'Universal Life', 500000.00, 285.00, NULL, 0, 43, 'Male', 'Fair', '2025-11-25 23:59:59', 'Active');

-- Insert sample appointments
INSERT OR IGNORE INTO Appointments (Id, ClientId, AgentId, Type, Title, Description, ScheduledDate, Duration, Location, Status) VALUES
(1, 1, 1, 'Initial Consultation', 'Life Insurance Consultation - Alice Brown', 'Initial meeting to discuss life insurance needs and options', '2025-10-20 10:00:00', 60, 'Office - Conference Room A', 'Scheduled'),
(2, 2, 1, 'Policy Review', 'Annual Policy Review - Bob Davis', 'Review existing policies and discuss updates', '2025-10-22 14:30:00', 45, 'Client Location', 'Scheduled'),
(3, NULL, 2, 'Lead Meeting', 'Auto Insurance Quote - Frank Miller', 'Meet with lead to provide auto insurance quote', '2025-10-22 14:00:00', 30, 'Office - Meeting Room B', 'Scheduled'),
(4, 4, 1, 'Policy Signing', 'Policy Documentation - David Lee', 'Finalize and sign insurance policy documents', '2025-10-19 15:30:00', 90, 'Office - Conference Room A', 'Scheduled');

-- Insert sample policies
INSERT OR IGNORE INTO Policies (Id, PolicyNumber, ClientId, AgentId, QuoteId, ProductType, CoverageAmount, PremiumAmount, PaymentFrequency, StartDate, EndDate, Status, NextRenewalDate) VALUES
(1, 'POL-2024-001', 1, 1, 1, 'Term Life', 250000.00, 45.50, 'Monthly', '2024-06-01 00:00:00', '2044-06-01 00:00:00', 'Active', '2025-06-01 00:00:00'),
(2, 'POL-2024-002', 2, 1, 2, 'Whole Life', 100000.00, 125.75, 'Monthly', '2024-03-15 00:00:00', NULL, 'Active', NULL),
(3, 'POL-2023-015', 4, 1, NULL, 'Auto Insurance', 25000.00, 95.00, 'Monthly', '2023-12-01 00:00:00', '2024-12-01 00:00:00', 'Expired', NULL);

-- Insert sample claims
INSERT OR IGNORE INTO Claims (Id, PolicyId, ClientId, AgentId, ClaimNumber, Type, Amount, Status, DateOfLoss, Description, EstimatedSettlementDate) VALUES
(1, 3, 4, 1, 'CLM-2024-001', 'Auto Accident', 8500.00, 'In Process', '2024-09-15 16:30:00', 'Vehicle collision at intersection, moderate damage to front end', '2024-11-01 00:00:00'),
(2, 1, 1, 1, 'CLM-2024-002', 'Medical Exam', 250.00, 'Approved', '2024-08-20 09:00:00', 'Annual medical examination required by policy', NULL);

-- Insert some test conversation states
INSERT OR IGNORE INTO UserConversations (ChatId, ConversationType, Step, Data) VALUES
(1074298543, NULL, 0, '{}'),
(170461838, NULL, 0, '{}');

-- Performance optimization: Update statistics
-- ANALYZE; -- SQLite
-- UPDATE STATISTICS; -- SQL Server