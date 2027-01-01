using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.Caching.Distributed.MongoDB;
using Skidbladnir.Modules;

var useModules = args.Contains("--modules", StringComparer.OrdinalIgnoreCase);
var builder = Host.CreateApplicationBuilder(args);
var configuration = new DistributedCacheMongoModuleConfiguration
{
    ConnectionString = builder.Configuration.GetConnectionString("Mongo")
                     ?? "mongodb://localhost:27017/skidbladnir_sample"
};

if (useModules)
{
    // Module-based registration; DistributedCacheMongoModule calls AddMongoDistributedCache during Configure.
    builder.Services.AddSkidbladnirModules<SampleModule>(
        modules => modules.Add(configuration),
        builder.Configuration);
}
else
{
    // Direct registration without Skidbladnir.Modules.
    builder.Services.AddMongoDistributedCache(configuration);
}

using var host = builder.Build();
var cache = host.Services.GetRequiredService<IDistributedCache>();

await cache.SetStringAsync("sample:key", "value from Skidbladnir v3", new DistributedCacheEntryOptions
{
    SlidingExpiration = TimeSpan.FromMinutes(5)
});

Console.WriteLine($"Cached value: {await cache.GetStringAsync("sample:key")}");

public sealed class SampleModule : Module
{
    public override Type[] DependsModules => new[] { typeof(DistributedCacheMongoModule) };
}
