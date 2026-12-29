using CheckIn.Application;
using CheckIn.Domain;
using CheckIn.Infrastructure.Files;
using CheckIn.Infrastructure.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CheckIn.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config, string dataDir)
    {
        if (string.Equals(config["Storage"], "SqlServer", StringComparison.OrdinalIgnoreCase))
        {
#if SQLSERVER
            var cs = config.GetConnectionString("Default")
                ?? throw new InvalidOperationException("Thiếu ConnectionStrings:Default");
            var store = new SqlServer.SqlStore(() => new Microsoft.Data.SqlClient.SqlConnection(cs));
            services.AddSingleton<IOrderRepository>(store).AddSingleton<IUserRepository>(store)
                .AddSingleton<ICompanyRepository>(store).AddSingleton<IRoleRepository>(store)
                .AddSingleton<IPermissionRepository>(store).AddSingleton<IOrderStatusRepository>(store)
                .AddSingleton<IOrderTypeRepository>(store);
#else
            throw new InvalidOperationException("Hãy đặt UseSqlServer=true trong CheckIn.Infrastructure.csproj rồi build lại.");
#endif
        }
        else
        {
            var store = new JsonStore(Path.Combine(dataDir, "data.json"));
            services.AddSingleton<IOrderRepository>(store).AddSingleton<IUserRepository>(store)
                .AddSingleton<ICompanyRepository>(store).AddSingleton<IRoleRepository>(store)
                .AddSingleton<IPermissionRepository>(store).AddSingleton<IOrderStatusRepository>(store)
                .AddSingleton<IOrderTypeRepository>(store);
        }

        services.AddSingleton<IPhotoStorage>(new LocalPhotoStorage(Path.Combine(dataDir, "photos")));
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<IClock, SystemClock>();
        return services;
    }
}

internal sealed class SystemClock : IClock { public DateTimeOffset Now => DateTimeOffset.UtcNow; }

internal sealed class PasswordService : IPasswordService
{
    private readonly PasswordHasher<User> _hasher = new();
    public string Hash(string password) => _hasher.HashPassword(null!, password);
    public bool Verify(string hash, string password) =>
        _hasher.VerifyHashedPassword(null!, hash, password) != PasswordVerificationResult.Failed;
}
