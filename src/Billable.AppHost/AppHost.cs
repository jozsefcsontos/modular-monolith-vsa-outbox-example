var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .WithPgAdmin();

var database = postgres.AddDatabase("billable");

builder.AddProject<Projects.Billable_Api>("api")
    .WithReference(database)
    .WaitFor(database);

builder.Build().Run();
