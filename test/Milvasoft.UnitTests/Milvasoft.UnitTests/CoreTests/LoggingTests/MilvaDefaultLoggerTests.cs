using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Milvasoft.Core;
using Milvasoft.Core.Abstractions;
using Milvasoft.Core.Logging;
using Moq;

namespace Milvasoft.UnitTests.CoreTests.LoggingTests;

[Trait("Core Unit Tests", "Milvasoft.Core default logger unit tests.")]
public class MilvaDefaultLoggerTests
{
    private sealed class ListLogger : ILogger<MilvaDefaultLogger>
    {
        public List<(LogLevel Level, string Message, Exception Exception)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception), exception));
    }

    [Fact]
    public async Task Log_ShouldWriteTheEntryAsItIs()
    {
        // Arrange
        var logger = new ListLogger();
        var milvaLogger = new MilvaDefaultLogger(logger);
        const string entry = "{\"name\":\"{0}\"}";

        // Act
        milvaLogger.Log(entry);
        await milvaLogger.LogAsync(entry);
        milvaLogger.Information(entry);

        // Assert
        logger.Entries.Should().Equal((LogLevel.Information, entry, null), (LogLevel.Information, entry, null), (LogLevel.Information, entry, null));
    }

    [Fact]
    public void LevelMethods_ShouldUseTheMatchingLevels()
    {
        // Arrange
        var logger = new ListLogger();
        var milvaLogger = new MilvaDefaultLogger(logger);
        var exception = new InvalidOperationException();

        // Act
        milvaLogger.Verbose("m");
        milvaLogger.Verbose("m {Value}", 1);
        milvaLogger.Verbose(exception, "m");
        milvaLogger.Verbose(exception, "m {Value}", 1);
        milvaLogger.Debug("m");
        milvaLogger.Debug("m {Value}", 1);
        milvaLogger.Debug(exception, "m");
        milvaLogger.Debug(exception, "m {Value}", 1);
        milvaLogger.Information("m");
        milvaLogger.Information("m {Value}", 1);
        milvaLogger.Information(exception, "m");
        milvaLogger.Information(exception, "m {Value}", 1);
        milvaLogger.Warning("m");
        milvaLogger.Warning("m {Value}", 1);
        milvaLogger.Warning(exception, "m");
        milvaLogger.Warning(exception, "m {Value}", 1);
        milvaLogger.Error("m");
        milvaLogger.Error("m {Value}", 1);
        milvaLogger.Error(exception, "m");
        milvaLogger.Error(exception, "m {Value}", 1);
        milvaLogger.Fatal("m");
        milvaLogger.Fatal("m {Value}", 1);
        milvaLogger.Fatal(exception, "m");
        milvaLogger.Fatal(exception, "m {Value}", 1);

        // Assert
        LogLevel[] levels = [LogLevel.Trace, LogLevel.Debug, LogLevel.Information, LogLevel.Warning, LogLevel.Error, LogLevel.Critical];
        var expected = levels.SelectMany(level => new[]
        {
            (level, "m", (Exception)null),
            (level, "m 1", null),
            (level, "m", exception),
            (level, "m 1", exception)
        });

        logger.Entries.Should().Equal(expected);
    }

    [Fact]
    public void AddMilvaDefaultLogger_ShouldRegisterOnce()
    {
        // Act
        using var provider = new ServiceCollection().AddMilvaDefaultLogger().AddMilvaDefaultLogger().BuildServiceProvider();

        // Assert
        provider.GetServices<IMilvaLogger>().Should().ContainSingle().Which.Should().BeOfType<MilvaDefaultLogger>();
    }

    [Fact]
    public void AddMilvaDefaultLogger_ShouldKeepAnEarlierRegistration()
    {
        // Arrange
        var own = Mock.Of<IMilvaLogger>();

        // Act
        using var provider = new ServiceCollection().AddSingleton(own).AddMilvaDefaultLogger().BuildServiceProvider();

        // Assert
        provider.GetServices<IMilvaLogger>().Should().ContainSingle().Which.Should().BeSameAs(own);
    }
}
