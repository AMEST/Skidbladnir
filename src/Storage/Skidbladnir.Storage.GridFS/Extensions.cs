using System;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver.GridFS;
using Skidbladnir.Storage.Abstractions;

[assembly: InternalsVisibleTo("Skidbladnir.Storage.Tests")]

namespace Skidbladnir.Storage.GridFS
{
    public static class Extensions
    {
        public static IServiceCollection AddGridFsStorage(this IServiceCollection services, GridFsStorageConfiguration configuration)
        {
            var storageInfo = new GridFsStorageInfo(configuration.ConnectionString);
            services.AddSingleton<GridFsStorageInfo>(storageInfo);
            services.AddSingleton<IStorage<GridFsStorageInfo>, GridFsStorage<GridFsStorageInfo>>();
            services.AddSingleton<BucketFactory<GridFsStorageInfo>>();
            return services;
        }

        public static IServiceCollection AddGridFsStorage<TStorageInfo>(this IServiceCollection services, string name, GridFsStorageConfiguration configuration)
            where TStorageInfo : GridFsStorageInfo
        {
            var infoType = typeof(TStorageInfo);
            var constructorInfo = infoType.GetConstructor(new[] { typeof(string), typeof(string) });
            if (constructorInfo == null)
                throw new InvalidOperationException("Can't find constructor with 2 string input params");

            var storageInfo = (TStorageInfo)constructorInfo.Invoke(new[] { name, configuration.ConnectionString });
            services.AddSingleton<TStorageInfo>(storageInfo);
            services.AddSingleton<IStorage<TStorageInfo>, GridFsStorage<TStorageInfo>>();
            services.AddSingleton<BucketFactory<TStorageInfo>>();
            return services;
        }

        internal static string NormilizePath(this string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "/";

            var normalizedPath = string.Join("/",
                path.Replace("\\", "/").Split('/', StringSplitOptions.RemoveEmptyEntries));
            return $"/{normalizedPath}";
        }

        internal static FileInfo ToFileInfo(this GridFSFileInfo info)
        {
            return new FileInfo(info.Filename, info.Length, info.UploadDateTime);
        }
    }
}