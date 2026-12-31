using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Middlewares;
using Milvasoft.Middlewares.Idempotency;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Testcontainers.PostgreSql;

namespace Milvasoft.IntegrationTests.DataAccessTests.EfCoreTests;

/// <summary>
/// Shows that an application can keep the idempotency keys in its own table: a scoped store with a DbContext, the user id and the key of
/// the client as primary key.
/// </summary>
[Trait("Idempotency Integration Tests", "Integration tests for an idempotency store of an application in PostgreSQL.")]
public sealed class DatabaseIdempotencyStoreTests(DatabaseIdempotencyStoreTests.DatabaseFixture database) : IClassFixture<DatabaseIdempotencyStoreTests.DatabaseFixture>
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(1);

    private readonly DatabaseFixture _database = database;
    private readonly string _clientKey = Guid.NewGuid().ToString("N");

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReserveAsync_WithConcurrentCalls_ShouldHaveOneOwner()
    {
        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => UseStoreAsync(store => store.ReserveAsync($"1:{_clientKey}", "print", _duration, CancellationToken))));

        // Assert
        results.Should().ContainSingle(r => r.State == IdempotencyReservationState.Acquired);
        results.Count(r => r.State == IdempotencyReservationState.InProgress).Should().Be(19);
    }

    [Fact]
    public async Task AbandonedReservation_ShouldBeTakenOverAndNotBeTouchedByItsOldOwner()
    {
        // Arrange
        var key = $"1:{_clientKey}";
        var response = new IdempotentResponse { StatusCode = 200, Body = [] };
        var abandoned = await UseStoreAsync(store => store.ReserveAsync(key, "print", TimeSpan.FromMilliseconds(1), CancellationToken));
        await Task.Delay(50, CancellationToken);

        // Act
        var next = await UseStoreAsync(store => store.ReserveAsync(key, "print", _duration, CancellationToken));
        var isCompletedByOldOwner = await UseStoreAsync(store => store.CompleteAsync(abandoned, response, _duration, CancellationToken));
        var isReleasedByOldOwner = await UseStoreAsync(store => store.ReleaseAsync(abandoned, CancellationToken));
        var isCompleted = await UseStoreAsync(store => store.CompleteAsync(next, response, _duration, CancellationToken));

        // Assert
        next.State.Should().Be(IdempotencyReservationState.Acquired);
        isCompletedByOldOwner.Should().BeFalse();
        isReleasedByOldOwner.Should().BeFalse();
        isCompleted.Should().BeTrue();
    }

    [Fact]
    public async Task IdempotentAction_ShouldUseTheTableOfTheApplication()
    {
        // Arrange
        var calls = new CallCounter();
        await using var app = await StartAsync(calls);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        // Act
        using var failed = await SendAsync(client, "invalid");
        using var first = await SendAsync(client, "editor");
        using var repeated = await SendAsync(client, "editor");
        using var reused = await SendAsync(client, "viewer");

        // Assert: the failed attempt released the key.
        failed.StatusCode.Should().Be(HttpStatusCode.OK);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        repeated.StatusCode.Should().Be(HttpStatusCode.OK);
        reused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await repeated.Content.ReadAsStringAsync(CancellationToken)).Should().Be(await first.Content.ReadAsStringAsync(CancellationToken)).And.Contain("editor");
        calls.Count.Should().Be(2);

        await using var context = _database.CreateContext();
        var row = await context.IdempotencyKeys.SingleAsync(k => k.UserId == 42 && k.Key == _clientKey, CancellationToken);
        row.StatusCode.Should().Be(200);
        row.Body.Should().NotBeEmpty();
    }

    private async Task<T> UseStoreAsync<T>(Func<DatabaseIdempotencyStore, Task<T>> operation)
    {
        await using var context = _database.CreateContext();

        return await operation(new DatabaseIdempotencyStore(context));
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, string name)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/roles") { Content = new StringContent($"\"{name}\"", Encoding.UTF8, "application/json") };

        request.Headers.Add("Idempotency-Key", _clientKey);

        return await client.SendAsync(request, CancellationToken);
    }

    private async Task<WebApplication> StartAsync(CallCounter calls)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.Services.AddSingleton(calls);
        builder.Services.AddScoped(_ => _database.CreateContext());
        builder.Services.AddScoped<IIdempotencyStore, DatabaseIdempotencyStore>();
        builder.Services.AddMilvaIdempotency(options =>
        {
            options.KeyReusedStatusCode = 409;
            options.KeyFactory = request => request.UserId == null ? null : $"{request.UserId}:{request.ClientKey}";
        });
        builder.Services.AddMvcCore().AddApplicationPart(typeof(IdempotentRolesController).Assembly);

        var app = builder.Build();

        app.UseMilvaExceptionHandling();
        app.Use((context, next) =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "Test"));
            return next(context);
        });
        app.UseRouting();
        app.MapControllers();

        await app.StartAsync(CancellationToken);

        return app;
    }

    #region Fixture

    public sealed class StoredIdempotencyKey
    {
        public int UserId { get; set; }
        public string Key { get; set; }
        public string Fingerprint { get; set; }
        public string OwnerToken { get; set; }
        public DateTime ExpiresAt { get; set; }
        public int? StatusCode { get; set; }
        public string ContentType { get; set; }
        public byte[] Body { get; set; }
        public string Headers { get; set; }
    }

    public sealed class IdempotencyDbContext(DbContextOptions<IdempotencyDbContext> options) : DbContext(options)
    {
        public DbSet<StoredIdempotencyKey> IdempotencyKeys { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<StoredIdempotencyKey>().HasKey(k => new { k.UserId, k.Key });
    }

    // The same store is documented in docs/ai/middlewares.md.
    public sealed class DatabaseIdempotencyStore(IdempotencyDbContext context) : IIdempotencyStore
    {
        private readonly IdempotencyDbContext _context = context;

        public async Task<IdempotencyReservation> ReserveAsync(string key, string fingerprint, TimeSpan duration, CancellationToken cancellationToken = default)
        {
            var (userId, clientKey) = Split(key);
            var reservation = IdempotencyReservation.Acquired(key, fingerprint);

            // One statement: a new key is inserted, a row whose time has ended is taken over, any other row is left as it is.
            var reserved = await _context.Database.ExecuteSqlAsync($"""
                INSERT INTO "IdempotencyKeys" AS k ("UserId", "Key", "Fingerprint", "OwnerToken", "ExpiresAt")
                VALUES ({userId}, {clientKey}, {fingerprint}, {reservation.OwnerToken}, now() + {duration})
                ON CONFLICT ("UserId", "Key") DO UPDATE
                   SET "Fingerprint" = excluded."Fingerprint", "OwnerToken" = excluded."OwnerToken", "ExpiresAt" = excluded."ExpiresAt",
                       "StatusCode" = NULL, "ContentType" = NULL, "Body" = NULL, "Headers" = NULL
                 WHERE k."ExpiresAt" < now()
                """, cancellationToken);

            if (reserved == 1)
                return reservation;

            var stored = await _context.IdempotencyKeys.AsNoTracking().FirstOrDefaultAsync(k => k.UserId == userId && k.Key == clientKey, cancellationToken);

            // Released between the two statements: the client tries again.
            if (stored == null)
                return IdempotencyReservation.InProgress(key, fingerprint);

            return stored.StatusCode == null
                ? IdempotencyReservation.InProgress(key, stored.Fingerprint)
                : IdempotencyReservation.Completed(key, stored.Fingerprint, new IdempotentResponse
                {
                    StatusCode = stored.StatusCode.Value,
                    ContentType = stored.ContentType,
                    Body = stored.Body,
                    Headers = JsonSerializer.Deserialize<Dictionary<string, string>>(stored.Headers)
                });
        }

        public async Task<bool> CompleteAsync(IdempotencyReservation reservation, IdempotentResponse response, TimeSpan retentionPeriod, CancellationToken cancellationToken = default)
        {
            var (userId, clientKey) = Split(reservation.Key);
            var headers = JsonSerializer.Serialize(response.Headers);

            return await _context.Database.ExecuteSqlAsync($"""
                UPDATE "IdempotencyKeys"
                   SET "StatusCode" = {response.StatusCode}, "ContentType" = {response.ContentType}, "Body" = {response.Body}, "Headers" = {headers},
                       "ExpiresAt" = now() + {retentionPeriod}
                 WHERE "UserId" = {userId} AND "Key" = {clientKey} AND "OwnerToken" = {reservation.OwnerToken}
                   AND "StatusCode" IS NULL AND "ExpiresAt" >= now()
                """, cancellationToken) == 1;
        }

        public async Task<bool> ReleaseAsync(IdempotencyReservation reservation, CancellationToken cancellationToken = default)
        {
            var (userId, clientKey) = Split(reservation.Key);

            return await _context.IdempotencyKeys.Where(k => k.UserId == userId && k.Key == clientKey && k.OwnerToken == reservation.OwnerToken && k.StatusCode == null)
                                                 .ExecuteDeleteAsync(cancellationToken) == 1;
        }

        // Format of KeyFactory: "{user id}:{key of the client}".
        private static (int UserId, string ClientKey) Split(string key)
        {
            var separator = key.IndexOf(':');

            return (int.Parse(key[..separator]), key[(separator + 1)..]);
        }
    }

    public sealed class DatabaseFixture : IAsyncLifetime
    {
        private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:latest").WithCleanUp(true).Build();

        public IdempotencyDbContext CreateContext()
            => new(new DbContextOptionsBuilder<IdempotencyDbContext>().UseNpgsql(_container.GetConnectionString()).Options);

        public async ValueTask InitializeAsync()
        {
            await _container.StartAsync();

            await using var context = CreateContext();

            await context.Database.EnsureCreatedAsync();
        }

        public ValueTask DisposeAsync() => _container.DisposeAsync();
    }

    #endregion
}

public sealed class CallCounter
{
    public int Count { get; set; }
}

// Not nested, MVC only finds top level controllers.
[Route("roles")]
public class IdempotentRolesController(CallCounter calls) : ControllerBase
{
    private readonly CallCounter _calls = calls;

    [HttpPost]
    [MilvaIdempotent]
    public Response<string> Create([FromBody] string name)
    {
        _calls.Count++;

        return name == "invalid" ? Response<string>.Error(name, "Invalid") : Response<string>.Success($"{name}-{_calls.Count}");
    }
}
