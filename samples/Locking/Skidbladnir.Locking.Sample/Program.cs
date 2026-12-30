using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.Locking.Abstractions;
using Skidbladnir.Modules;

var useModules = args.Contains("--modules", StringComparer.OrdinalIgnoreCase);
var builder = Host.CreateApplicationBuilder(args);

if (useModules)
{
    // Module-based registration: SampleModule calls AddInMemoryLockService() during Configure.
    builder.Services.AddSkidbladnirModules<SampleModule>(configuration: builder.Configuration);
}
else
{
    // Direct registration without Skidbladnir.Modules.
    builder.Services.AddInMemoryLockService();
}

using var host = builder.Build();
var locks = host.Services.GetRequiredService<ILockService>();

await using (var acquired = await locks.AcquireLockAsync("sample-resource"))
{
    var concurrent = await locks.TryAcquireLockAsync(
        "sample-resource", timeout: TimeSpan.FromMilliseconds(100));
    Console.WriteLine(concurrent is null
        ? "Lock is already held by the current scope"
        : "Unexpected lock acquisition");
}

await using var afterRelease = await locks.AcquireLockAsync(
    "sample-resource", timeout: TimeSpan.FromMilliseconds(100));
Console.WriteLine("Lock acquired after release");

public sealed class SampleModule : Module
{
    public override void Configure(IServiceCollection services)
    {
        services.AddInMemoryLockService();
    }
}
