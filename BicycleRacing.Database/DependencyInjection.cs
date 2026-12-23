using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BicycleRacing.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddBicycleRacingDatabase(
        this IServiceCollection serviceCollection,
        string connectionString)
    {
        serviceCollection.AddDbContext<ApplicationDbContext>(dbContextOptionsBuilder =>
            dbContextOptionsBuilder.UseSqlServer(connectionString));

        return serviceCollection;
    }
}
