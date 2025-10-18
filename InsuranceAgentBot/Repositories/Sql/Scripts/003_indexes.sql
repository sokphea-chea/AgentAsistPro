-- Performance indexes for AgentAssist database
-- These indexes improve query performance for common operations

-- Clients indexes
CREATE INDEX IF NOT EXISTS IX_Clients_Email ON Clients(Email);
CREATE INDEX IF NOT EXISTS IX_Clients_Phone ON Clients(Phone);
CREATE INDEX IF NOT EXISTS IX_Clients_Name ON Clients(Name);
CREATE INDEX IF NOT EXISTS IX_Clients_CreatedAt ON Clients(CreatedAt);

-- Leads indexes
CREATE INDEX IF NOT EXISTS IX_Leads_Email ON Leads(Email);
CREATE INDEX IF NOT EXISTS IX_Leads_Phone ON Leads(Phone);
CREATE INDEX IF NOT EXISTS IX_Leads_Status ON Leads(Status);
CREATE INDEX IF NOT EXISTS IX_Leads_Priority ON Leads(Priority);
CREATE INDEX IF NOT EXISTS IX_Leads_Source ON Leads(Source);
CREATE INDEX IF NOT EXISTS IX_Leads_FollowUpDate ON Leads(FollowUpDate);
CREATE INDEX IF NOT EXISTS IX_Leads_AssignedAgentId ON Leads(AssignedAgentId);
CREATE INDEX IF NOT EXISTS IX_Leads_CreatedAt ON Leads(CreatedAt);

-- Agents indexes
CREATE INDEX IF NOT EXISTS IX_Agents_Email ON Agents(Email);
CREATE INDEX IF NOT EXISTS IX_Agents_TelegramChatId ON Agents(TelegramChatId);
CREATE INDEX IF NOT EXISTS IX_Agents_Department ON Agents(Department);
CREATE INDEX IF NOT EXISTS IX_Agents_IsActive ON Agents(IsActive);

-- Quotes indexes
CREATE INDEX IF NOT EXISTS IX_Quotes_ClientId ON Quotes(ClientId);
CREATE INDEX IF NOT EXISTS IX_Quotes_AgentId ON Quotes(AgentId);
CREATE INDEX IF NOT EXISTS IX_Quotes_Status ON Quotes(Status);
CREATE INDEX IF NOT EXISTS IX_Quotes_ValidUntil ON Quotes(ValidUntil);
CREATE INDEX IF NOT EXISTS IX_Quotes_CreatedAt ON Quotes(CreatedAt);
CREATE INDEX IF NOT EXISTS IX_Quotes_ProductType ON Quotes(ProductType);

-- Appointments indexes
CREATE INDEX IF NOT EXISTS IX_Appointments_ClientId ON Appointments(ClientId);
CREATE INDEX IF NOT EXISTS IX_Appointments_LeadId ON Appointments(LeadId);
CREATE INDEX IF NOT EXISTS IX_Appointments_AgentId ON Appointments(AgentId);
CREATE INDEX IF NOT EXISTS IX_Appointments_ScheduledDate ON Appointments(ScheduledDate);
CREATE INDEX IF NOT EXISTS IX_Appointments_Status ON Appointments(Status);
CREATE INDEX IF NOT EXISTS IX_Appointments_Type ON Appointments(Type);
CREATE INDEX IF NOT EXISTS IX_Appointments_ReminderSent ON Appointments(ReminderSent);

-- Claims indexes
CREATE INDEX IF NOT EXISTS IX_Claims_PolicyId ON Claims(PolicyId);
CREATE INDEX IF NOT EXISTS IX_Claims_ClientId ON Claims(ClientId);
CREATE INDEX IF NOT EXISTS IX_Claims_AgentId ON Claims(AgentId);
CREATE INDEX IF NOT EXISTS IX_Claims_ClaimNumber ON Claims(ClaimNumber);
CREATE INDEX IF NOT EXISTS IX_Claims_Status ON Claims(Status);
CREATE INDEX IF NOT EXISTS IX_Claims_Type ON Claims(Type);
CREATE INDEX IF NOT EXISTS IX_Claims_DateSubmitted ON Claims(DateSubmitted);

-- Policies indexes
CREATE INDEX IF NOT EXISTS IX_Policies_PolicyNumber ON Policies(PolicyNumber);
CREATE INDEX IF NOT EXISTS IX_Policies_ClientId ON Policies(ClientId);
CREATE INDEX IF NOT EXISTS IX_Policies_AgentId ON Policies(AgentId);
CREATE INDEX IF NOT EXISTS IX_Policies_Status ON Policies(Status);
CREATE INDEX IF NOT EXISTS IX_Policies_NextRenewalDate ON Policies(NextRenewalDate);
CREATE INDEX IF NOT EXISTS IX_Policies_ProductType ON Policies(ProductType);
CREATE INDEX IF NOT EXISTS IX_Policies_StartDate ON Policies(StartDate);

-- User conversations indexes
CREATE INDEX IF NOT EXISTS IX_UserConversations_ConversationType ON UserConversations(ConversationType);
CREATE INDEX IF NOT EXISTS IX_UserConversations_UpdatedAt ON UserConversations(UpdatedAt);

-- Composite indexes for common query patterns
CREATE INDEX IF NOT EXISTS IX_Leads_Status_Priority ON Leads(Status, Priority);
CREATE INDEX IF NOT EXISTS IX_Appointments_AgentId_Date ON Appointments(AgentId, ScheduledDate);
CREATE INDEX IF NOT EXISTS IX_Policies_ClientId_Status ON Policies(ClientId, Status);
CREATE INDEX IF NOT EXISTS IX_Claims_Status_DateSubmitted ON Claims(Status, DateSubmitted);
CREATE INDEX IF NOT EXISTS IX_Quotes_AgentId_Status ON Quotes(AgentId, Status);