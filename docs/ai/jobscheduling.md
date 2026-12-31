# Milvasoft.JobScheduling

Cron jobs as hosted services.

**Use** for periodic work inside one application instance (cleanup, sync).
**Do not use** it when a job must run exactly once across instances, survive restarts or be retried: there is no persistence, lock or retry.

## Registration

```csharp
using Milvasoft.JobScheduling;

services.AddMilvaCronJob<CleanupJob>(config =>
{
    config.Name = nameof(CleanupJob);
    config.CronExpression = "0 0 3 * * *";      // second minute hour day month weekday
    config.TimeZoneInfo = TimeZoneInfo.Utc;
});
```

## Types

- `MilvaCronJobService`: constructors `(IScheduleConfig scheduleConfig)` and `(IScheduleConfig scheduleConfig, ILogger logger)`; override `Task ExecuteAsync(CancellationToken cancellationToken)`.
  Optional overrides: `OnExecutionFailedAsync(Exception exception, CancellationToken cancellationToken)`.
- `IScheduleConfig`: `Name`, `CronExpression`, `TimeZoneInfo`, `UseUtcDateTimes`, `CronFormat` (`Cronos.CronFormat`).

## Example

```csharp
public class CleanupJob(IScheduleConfig config, IServiceScopeFactory scopes, ILogger<CleanupJob> logger)
    : MilvaCronJobService(config, logger)
{
    public override async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
```

## Pitfalls

- The default `CronFormat` has a **seconds** field. A five field expression throws unless you set `config.CronFormat = CronFormat.Standard`.
- Without `TimeZoneInfo` the local time zone is used, unless `UseUtcDateTimes` is true.
- The job is a singleton: create a scope for scoped services such as `DbContext`.
- Every instance of the application runs every job.
- Occurrences missed while the application was down are not replayed. A run that overlaps the next occurrence delays it.
- An exception is logged and the schedule continues.
