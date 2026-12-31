using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.DataAccess.EfCore;
using Milvasoft.DataAccess.EfCore.DbContextBase;
using Milvasoft.DataAccess.EfCore.RepositoryBase.Abstract;

namespace Milvasoft.UnitTests.DataAccessTests.EfCoreTests;

[Trait("EF Core Data Access Unit Tests", "Unit tests for Milvasoft.DataAccess.EfCore unit testable parts.")]
public class InjectedDbContextTests
{
    public class InjectedContextFixture(DbContextOptions<InjectedContextFixture> options) : MilvaDbContext(options);

    #region Same instance

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddInjectedDbContext_WithAddDbContext_ShouldResolveTheContextOfTheScope(bool injectedFirst)
    {
        // Arrange
        var services = new ServiceCollection();

        if (injectedFirst)
            services.AddInjectedDbContext<InjectedContextFixture>();

        services.AddDbContext<InjectedContextFixture>(UseInMemory);

        if (!injectedFirst)
            services.AddInjectedDbContext<InjectedContextFixture>();

        using var provider = Build(services);
        using var scope = provider.CreateScope();
        using var otherScope = provider.CreateScope();

        // Act
        var injected = scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();
        var context = scope.ServiceProvider.GetRequiredService<InjectedContextFixture>();
        var otherInjected = otherScope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();

        // Assert
        injected.Should().BeSameAs(context);
        otherInjected.Should().NotBeSameAs(injected);
        scope.ServiceProvider.GetRequiredService<IContextRepository>().Should().NotBeNull();
    }

    [Fact]
    public async Task AddInjectedDbContext_WithAddDbContext_ShouldDisposeTheContextWithTheScope()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddDbContext<InjectedContextFixture>(UseInMemory);
        services.AddInjectedDbContext<InjectedContextFixture>();
        await using var provider = Build(services);

        // Act
        InjectedContextFixture context;

        await using (var scope = provider.CreateAsyncScope())
        {
            context = (InjectedContextFixture)scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();
            IsUsable(context).Should().BeTrue();
        }

        // Assert
        IsUsable(context).Should().BeFalse();
    }

    [Fact]
    public void AddInjectedDbContext_WithAddDbContextFactory_ShouldResolveTheContextOfTheScopeAndKeepFactoryContextsSeparate()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddDbContextFactory<InjectedContextFixture>(UseInMemory);
        services.AddInjectedDbContext<InjectedContextFixture>();
        using var provider = Build(services);

        // Act
        using var created = provider.GetRequiredService<IDbContextFactory<InjectedContextFixture>>().CreateDbContext();

        using (var scope = provider.CreateScope())
        {
            var injected = scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();

            // Assert
            injected.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<InjectedContextFixture>());
            injected.Should().NotBeSameAs(created);
        }

        IsUsable(created).Should().BeTrue();
    }

    #endregion

    #region Pool and pooled factory

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddInjectedDbContext_WithPooledContexts_ShouldResolveTheContextOfTheScope(bool useFactory)
    {
        // Arrange
        using var provider = Build(useFactory ? CreatePooledFactoryServices() : CreatePooledServices());
        using var scope = provider.CreateScope();

        // Act
        var injected = scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();

        // Assert
        injected.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<InjectedContextFixture>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddInjectedDbContext_WithPooledContexts_ShouldNeverShareAContextBetweenScopes(bool useFactory)
    {
        // Arrange
        using var provider = Build(useFactory ? CreatePooledFactoryServices() : CreatePooledServices());

        // Act. A context that is returned to the pool twice would be given to two scopes at the same time.
        for (var i = 0; i < 3; i++)
        {
            using var warmUp = provider.CreateScope();
            warmUp.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();
            warmUp.ServiceProvider.GetRequiredService<InjectedContextFixture>();
        }

        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        using var third = provider.CreateScope();
        var contexts = new[] { first, second, third }.Select(s => s.ServiceProvider.GetRequiredService<InjectedContextFixture>()).ToList();

        // Assert
        contexts.Should().OnlyHaveUniqueItems();
        contexts.Should().OnlyContain(c => IsUsable(c));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddInjectedDbContext_WithPooledContexts_ShouldNotDisposeAContextThatAnotherScopeRentedMeanwhile(bool useFactory)
    {
        // Arrange. The probe is disposed between the disposables of the scope and rents contexts from the pool at that moment.
        var services = useFactory ? CreatePooledFactoryServices() : CreatePooledServices();
        services.AddScoped<RentOnDisposeProbe>();
        using var provider = Build(services);
        var rented = new List<InjectedContextFixture>();
        var scopes = new List<IServiceScope>();

        // Act
        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<InjectedContextFixture>();
            scope.ServiceProvider.GetRequiredService<RentOnDisposeProbe>().OnDispose = () =>
            {
                var newScope = provider.CreateScope();
                scopes.Add(newScope);
                rented.Add(newScope.ServiceProvider.GetRequiredService<InjectedContextFixture>());
            };
            scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();
        }

        // Assert
        rented.Should().ContainSingle();
        IsUsable(rented[0]).Should().BeTrue();

        using (var nextScope = provider.CreateScope())
            nextScope.ServiceProvider.GetRequiredService<InjectedContextFixture>().Should().NotBeSameAs(rented[0]);

        scopes.ForEach(s => s.Dispose());
    }

    #endregion

    #region Other lifetimes

    [Fact]
    public void AddInjectedDbContext_WithSingletonContext_ShouldNotDisposeTheSingletonWithTheScope()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddDbContext<InjectedContextFixture>(UseInMemory, ServiceLifetime.Singleton);
        services.AddInjectedDbContext<InjectedContextFixture>();
        using var provider = Build(services);

        // Act
        using (var scope = provider.CreateScope())
            scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>().Should().NotBeNull();

        // Assert
        IsUsable(provider.GetRequiredService<InjectedContextFixture>()).Should().BeTrue();
    }

    [Fact]
    public void AddInjectedDbContext_WithTransientContext_ShouldKeepOneInjectedContextPerScope()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddDbContext<InjectedContextFixture>(UseInMemory, ServiceLifetime.Transient);
        services.AddInjectedDbContext<InjectedContextFixture>();
        using var provider = Build(services);
        using var scope = provider.CreateScope();

        // Act
        var injected = scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();

        // Assert
        scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>().Should().BeSameAs(injected);
        scope.ServiceProvider.GetRequiredService<InjectedContextFixture>().Should().NotBeSameAs(injected);
    }

    [Fact]
    public void AddInjectedDbContext_WithOnlyOptionsRegistered_ShouldStillCreateTheContext()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(new DbContextOptionsBuilder<InjectedContextFixture>().UseInMemoryDatabase(nameof(InjectedDbContextTests)).Options);
        services.AddInjectedDbContext<InjectedContextFixture>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var injected = scope.ServiceProvider.GetRequiredService<IMilvaDbContextBase>();

        // Assert
        injected.Should().BeOfType<InjectedContextFixture>();
    }

    #endregion

    #region Setup

    public sealed class RentOnDisposeProbe : IDisposable
    {
        public Action OnDispose { get; set; }

        public void Dispose() => OnDispose?.Invoke();
    }

    private static void UseInMemory(DbContextOptionsBuilder builder) => builder.UseInMemoryDatabase(nameof(InjectedDbContextTests));

    private static ServiceProvider Build(IServiceCollection services)
        => services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private static ServiceCollection CreatePooledServices()
    {
        var services = new ServiceCollection();

        services.AddDbContextPool<InjectedContextFixture>(UseInMemory);
        services.AddInjectedDbContext<InjectedContextFixture>();

        return services;
    }

    private static ServiceCollection CreatePooledFactoryServices()
    {
        var services = new ServiceCollection();

        services.AddPooledDbContextFactory<InjectedContextFixture>(UseInMemory);
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<InjectedContextFixture>>().CreateDbContext());
        services.AddInjectedDbContext<InjectedContextFixture>();

        return services;
    }

    private static bool IsUsable(DbContext context)
    {
        try
        {
            return context.ChangeTracker != null;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    #endregion
}
