using System;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace Skidbladnir.DataProtection.MongoDb
{
    public static class IocExtensions
    {
        /// <summary>
        /// Persists Data Protection keys in the database named in the MongoDB connection string.
        /// </summary>
        public static IDataProtectionBuilder PersistKeysToMongoDb(this IDataProtectionBuilder builder,
            string connectionString, string collectionName = null)
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.Services.AddDataProtectionMongoDb(connectionString, collectionName);
            return builder;
        }

        /// <summary>
        /// Persists Data Protection keys in the configured MongoDB database and collection.
        /// </summary>
        public static IDataProtectionBuilder PersistKeysToMongoDb(this IDataProtectionBuilder builder,
            DataProtectionMongoModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.Services.AddDataProtectionMongoDb(configuration);
            return builder;
        }

        /// <summary>
        /// Persists Data Protection keys using an existing MongoDB database. The caller owns its client.
        /// </summary>
        public static IDataProtectionBuilder PersistKeysToMongoDb(this IDataProtectionBuilder builder,
            IMongoDatabase database, string collectionName = null)
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.Services.AddDataProtectionMongoDb(database, collectionName);
            return builder;
        }

        public static IServiceCollection AddDataProtectionMongoDb(this IServiceCollection services,
            string connectionString, string collectionName = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("A MongoDB connection string is required.", nameof(connectionString));
            var configuration = new DataProtectionMongoModuleConfiguration { ConnectionString = connectionString };
            if (!string.IsNullOrWhiteSpace(collectionName))
                configuration.CollectionName = collectionName;
            return services.AddDataProtectionMongoDb(configuration);
        }

        public static IServiceCollection AddDataProtectionMongoDb(this IServiceCollection services,
            DataProtectionMongoModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);
            if (string.IsNullOrWhiteSpace(configuration.ConnectionString))
                throw new ArgumentException("A MongoDB connection string is required.", nameof(configuration));

            services.TryAddSingleton(configuration);
            services.AddSingleton<MongoDbContext>();
            return AddXmlRepository(services,
                provider => new XmlRepository(() => provider.GetRequiredService<MongoDbContext>().Collection));
        }

        /// <summary>
        /// Configures Data Protection storage using an existing MongoDB database. The caller owns its client.
        /// </summary>
        public static IServiceCollection AddDataProtectionMongoDb(this IServiceCollection services,
            IMongoDatabase database, string collectionName = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(database);
            var name = string.IsNullOrWhiteSpace(collectionName)
                ? DataProtectionMongoModuleConfiguration.DefaultCollectionName
                : collectionName;
            return AddXmlRepository(services, _ => new XmlRepository(() => database.GetCollection<DbXmlKey>(name)));
        }

        private static IServiceCollection AddXmlRepository(IServiceCollection services,
            Func<IServiceProvider, IXmlRepository> createRepository)
        {
            services.AddDataProtection();

            // Capture the BSON conventions at service registration, as in v3.
            BsonClassMap.TryRegisterClassMap<DbXmlKey>();

            return services.AddSingleton(createRepository)
                .AddSingleton<IConfigureOptions<KeyManagementOptions>, DataProtectionOptionsConfigurator>();
        }
    }
}
