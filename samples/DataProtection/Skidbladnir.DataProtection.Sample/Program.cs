using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.DataProtection.MongoDb;
using Skidbladnir.Modules;

var useModules = args.Contains("--modules", StringComparer.OrdinalIgnoreCase);
var builder = Host.CreateApplicationBuilder(args);
var configuration = new DataProtectionMongoModuleConfiguration
{
    ConnectionString = builder.Configuration.GetConnectionString("Mongo")
                     ?? "mongodb://localhost:27017/skidbladnir_sample",
    CollectionName = "dataProtection"
};

if (useModules)
{
    // Module-based registration; DataProtectionMongoModule calls AddDataProtectionMongoDb during Configure.
    builder.Services.AddSkidbladnirModules<SampleModule>(
        modules => modules.Add(configuration),
        builder.Configuration);
}
else
{
    // Direct registration without Skidbladnir.Modules.
    builder.Services.AddDataProtection()
        .PersistKeysToMongoDb(configuration);
}

using var host = builder.Build();
var dataProtectionProvider = host.Services.GetRequiredService<IDataProtectionProvider>();
var protector = dataProtectionProvider.CreateProtector("Skidbladnir.Sample");

var plainText = "Hello from Skidbladnir v3";
var protectedText = protector.Protect(plainText);
Console.WriteLine($"Protected: {protectedText}");
Console.WriteLine($"Unprotected: {protector.Unprotect(protectedText)}");

public sealed class SampleModule : Module
{
    public override Type[] DependsModules => new[] { typeof(DataProtectionMongoModule) };
}
