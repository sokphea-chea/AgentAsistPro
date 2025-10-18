# SQL Repository Migration Guide

This project is prepared for SQL database support but currently uses JSON/Mock repositories for development.

## Current Status

- ✅ **SQL Infrastructure Ready**: Database connection factory, initializer, and scripts are implemented
- ✅ **Configuration Ready**: Connection strings configured for both SQLite and SQL Server
- ✅ **Migration Scripts**: Complete database schema, seed data, and indexes prepared
- ⏳ **SQL Repositories**: Interface contracts defined, implementation pending
- ✅ **Environment Switching**: DI container configured for easy provider switching

## How to Switch to SQL Database

### 1. Choose Your Database Provider

#### For SQLite (Development)
In `appsettings.Development.json`:
```json
{
  "ConnectionStrings": {
    "SqliteConnection": "Data Source=AgentBot_Dev.db"
  },
  "DatabaseSettings": {
    "Provider": "sqlite"
  }
}
```

#### For SQL Server (Production)
In `appsettings.json`:
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=InsuranceAgentBot;Trusted_Connection=true;MultipleActiveResultSets=true;"
  },
  "DatabaseSettings": {
    "Provider": "sqlserver"
  }
}
```

### 2. Implement SQL Repositories

Create these files in `Repositories/Sql/`:
- `SqlLeadRepository.cs` - implementing `ILeadRepository`
- `SqlClientRepository.cs` - implementing `IClientRepository`
- `SqlAppointmentRepository.cs` - implementing `IAppointmentRepository`
- `SqlClaimRepository.cs` - implementing `IClaimRepository`

### 3. Update Program.cs Registration

Replace the NotImplementedException with:
```csharp
// SQL Repository registrations
services.AddScoped<IClientRepository, SqlClientRepository>();
services.AddScoped<IClaimRepository, SqlClaimRepository>();
services.AddScoped<IAppointmentRepository, SqlAppointmentRepository>();
services.AddScoped<ILeadRepository, SqlLeadRepository>();
```

## Available Database Scripts

- `001_schema.sql` - Complete database schema with 8 tables
- `002_seed.sql` - Sample data for testing
- `003_indexes.sql` - Performance optimization indexes

## Database Schema Overview

The database includes these tables:
- **Clients** - Customer information
- **Leads** - Potential customers
- **Agents** - Insurance agents
- **Quotes** - Insurance quotes
- **Appointments** - Scheduled meetings
- **Claims** - Insurance claims
- **Policies** - Active insurance policies
- **UserConversations** - Chat history

## Testing the Migration

1. Set provider to "sqlite" in appsettings
2. Run the application - database will auto-initialize
3. Verify tables are created in the SQLite file
4. Test CRUD operations with your repositories

## Current Development

Currently using:
- `JsonLeadRepository` for lead management
- `MockClientRepository` for client data
- `MockClaimRepository` for claims
- `MockAppointmentRepository` for appointments

All JSON data is stored in local files and the SQL infrastructure is ready for when you need production-grade data persistence.