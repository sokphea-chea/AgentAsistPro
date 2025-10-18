# SQL Repository Documentation

## Overview
This folder contains SQL-based repository implementations using Dapper micro-ORM. These repositories implement the same interfaces as the existing JSON repositories, allowing for easy DI container swapping.

## Database Support
- **Development**: SQLite (file-based, zero-config)
- **Production**: SQL Server or PostgreSQL

## Structure
```
Repositories/Sql/
├── Scripts/
│   ├── 001_schema.sql      # Database schema creation
│   ├── 002_seed.sql        # Sample/mock data
│   └── 003_indexes.sql     # Performance indexes
├── SqlClientRepository.cs  # Client data operations
├── SqlLeadRepository.cs    # Lead management
├── SqlAppointmentRepository.cs
├── SqlClaimRepository.cs
├── SqlAgentRepository.cs
├── DatabaseConnectionFactory.cs # Connection management
└── DatabaseInitializer.cs # Setup and migration helper
```

## Setup Instructions

### 1. Development (SQLite)
```bash
# Set connection string in appsettings.Development.json
"ConnectionStrings": {
  "DefaultConnection": "Data Source=AgentAssist.db"
}
```

### 2. Production (SQL Server)
```bash
# Set connection string in environment variables or appsettings.Production.json
"ConnectionStrings": {
  "DefaultConnection": "Server=your-server;Database=AgentAssist;User Id=your-user;Password=your-password;"
}
```

### 3. Initialize Database
```csharp
// Run once on application startup
await DatabaseInitializer.InitializeAsync(connectionString);
```

## Usage in DI Container

### Replace JSON repositories with SQL repositories:
```csharp
// In Program.cs
builder.Services.AddScoped<IClientRepository, SqlClientRepository>();
builder.Services.AddScoped<ILeadRepository, SqlLeadRepository>();
builder.Services.AddScoped<IAppointmentRepository, SqlAppointmentRepository>();
builder.Services.AddScoped<IClaimRepository, SqlClaimRepository>();
builder.Services.AddScoped<IAgentRepository, SqlAgentRepository>();
```

## Migration from JSON
1. Run existing bot with JSON repositories to generate test data
2. Export JSON data to CSV/SQL scripts using provided utilities
3. Switch DI registration to SQL repositories
4. Import data using seed scripts
5. Test functionality

## Performance Notes
- All repositories use async/await patterns
- Indexes created on commonly searched fields
- Connection pooling handled by ADO.NET
- Prepared statements via Dapper for SQL injection protection

## Testing
Use in-memory SQLite for unit tests:
```csharp
var connectionString = "Data Source=:memory:";
```