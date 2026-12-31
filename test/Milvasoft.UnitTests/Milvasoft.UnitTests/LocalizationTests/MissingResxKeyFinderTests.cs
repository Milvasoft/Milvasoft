using FluentAssertions;
using Milvasoft.Core.Exceptions;
using Milvasoft.Core.Utils.Constants;
using Milvasoft.Localization.Resx.MissingKeys;

namespace Milvasoft.UnitTests.LocalizationTests;

public enum ResxKeyColor
{
    Red,
    Green
}

public enum ResxKeyShape
{
    Circle
}

public static class ResxKeyConstants
{
    public const string First = "FirstKey";
    public const string Second = nameof(Second);
    public const int NotAKey = 5;
}

[Trait("Localization Unit Tests", "Unit tests for Milvasoft.Localization projects.")]
public sealed class MissingResxKeyFinderTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "milva-resx-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _resources;
    private readonly string _source;

    public MissingResxKeyFinderTests()
    {
        _resources = Path.Combine(_root, "resources");
        _source = Path.Combine(_root, "src");
        Directory.CreateDirectory(_resources);
        Directory.CreateDirectory(_source);
    }

    public void Dispose() => Directory.Delete(_root, true);

    #region Rules

    [Fact]
    public async Task FindAsync_WithEveryRequiredKeyInEveryCulture_ShouldReturnEmpty()
    {
        WriteResx("SharedResource.en-US.resx", "Hello");
        WriteResx("SharedResource.tr-TR.resx", "Hello");

        var result = await FindAsync(o => o.AdditionalKeys = ["Hello"]);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task FindAsync_WithRequiredKeyInNoFile_ShouldReportItOncePerCultureWithoutFile()
    {
        WriteResx("SharedResource.en-US.resx", "Hello");
        WriteResx("SharedResource.tr-TR.resx", "Hello");
        WriteResx("Modules/Orders.en-US.resx", "Order");
        WriteResx("Modules/Orders.tr-TR.resx", "Order");

        var result = await FindAsync(o => o.AdditionalKeys = ["Hello", "Order", "Missing"]);

        result.Should().Equal(new MissingResxKey("Missing", "en-US", null), new MissingResxKey("Missing", "tr-TR", null));
    }

    [Fact]
    public async Task FindAsync_WithKeyInOneCultureOnly_ShouldReportTheFileOnce()
    {
        WriteResx("Modules/Orders.en-US.resx", "Order", "Total");
        WriteResx("Modules/Orders.tr-TR.resx", "Order");

        var result = await FindAsync(o => o.AdditionalKeys = ["Total"]);

        result.Should().Equal(new MissingResxKey("Total", "tr-TR", "Modules/Orders.tr-TR.resx"));
    }

    [Fact]
    public async Task FindAsync_WithResourceWithoutFileForACulture_ShouldReportItsKeys()
    {
        WriteResx("Shared.en-US.resx", "Hello");
        WriteResx("Shared.tr-TR.resx", "Hello");
        WriteResx("Orders.en-US.resx", "Order");

        var result = await FindAsync();

        result.Should().Equal(new MissingResxKey("Order", "tr-TR", "Orders.tr-TR.resx"));
    }

    [Fact]
    public async Task FindAsync_WithNeutralFile_ShouldCompareItWithTheCultureFiles()
    {
        WriteResx("SharedResource.resx", "Hello", "Bye");
        WriteResx("SharedResource.tr.resx", "Hello", "Extra");

        var result = await FindAsync();

        result.Should().Equal(new MissingResxKey("Extra", "", "SharedResource.resx"), new MissingResxKey("Bye", "tr", "SharedResource.tr.resx"));
    }

    [Fact]
    public async Task FindAsync_WithOnlyNeutralFile_ShouldCheckRequiredKeysOfNeutralCulture()
    {
        // The last part of the name is not a culture.
        WriteResx("App.Messages.resx", "Hello");

        var result = await FindAsync(o => o.AdditionalKeys = ["Hello", "Missing"]);

        result.Should().Equal(new MissingResxKey("Missing", "", null));
    }

    [Fact]
    public async Task FindAsync_WithLanguageIndependentResource_ShouldAcceptItsKeysForEveryCulture()
    {
        WriteResx("Shared.en-US.resx", "Hello");
        WriteResx("Shared.tr-TR.resx", "Hello");
        WriteResx("Symbols.resx", "Euro");

        var result = await FindAsync(o => o.AdditionalKeys = ["Hello", "Euro"]);

        result.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public async Task FindAsync_IncludeParentCultures_ShouldDecideWhetherParentTextsCount(bool includeParentCultures, int expectedCount)
    {
        WriteResx("Shared.tr.resx", "Hello", "Bye");
        WriteResx("Shared.tr-TR.resx");

        var result = await FindAsync(o =>
        {
            o.AdditionalKeys = ["Hello"];
            o.IncludeParentCultures = includeParentCultures;
        });

        result.Should().HaveCount(expectedCount);
    }

    [Fact]
    public async Task FindAsync_WithIgnoredKeys_ShouldNotReportThem()
    {
        WriteResx("Shared.en-US.resx", "Hello", "OnlyEnglish");
        WriteResx("Shared.tr-TR.resx", "Hello");

        var result = await FindAsync(o =>
        {
            o.AdditionalKeys = ["RunTime"];
            o.IgnoredKeys = ["RunTime", "OnlyEnglish"];
        });

        result.Should().BeEmpty();
    }

    #endregion

    #region Key sources

    [Fact]
    public async Task FindAsync_WithSourceFolder_ShouldFindStaticallyKnownKeys()
    {
        WriteResx("Shared.en-US.resx", "Known");
        WriteSource("Service.cs", """
            // localizer["InComment"]
            /// <code>localizer["InDoc"]</code>
            var a = localizer["Known"];
            var b = _milvaLocalizer["Literal", 5];
            var c = localizer?["Conditional"];
            var d = localizer[nameof(Product.Name)];
            var e = localizer[$"{prefix}.Dynamic"];
            throw new Exception(LocalizerKeys.PleaseEnterAValid);
            var f = localizer[LocalizerKeys.NotAConstant];
            """);
        WriteSource("obj/Generated.cs", """var a = localizer["Generated"];""");
        WriteSource("Migrations/Migration.cs", """var a = localizer["Migration"];""");

        var result = await FindAsync(o =>
        {
            o.SourceFolderPath = _source;
            o.ExcludedSourceFolderNames.Add("Migrations");
        });

        result.Select(m => m.Key).Should().BeEquivalentTo("Literal", "Conditional", "Name", LocalizerKeys.PleaseEnterAValid);
    }

    [Fact]
    public async Task FindAsync_WithConstantsAndEnums_ShouldRequireTheirKeys()
    {
        WriteResx("Shared.en-US.resx", "FirstKey", "ResxKeyColor.Red");

        var result = await FindAsync(o =>
        {
            o.KeyConstantTypes = [typeof(ResxKeyConstants)];
            o.EnumAssemblies = [typeof(ResxKeyColor).Assembly];
            o.EnumFilter = t => t == typeof(ResxKeyColor);
        });

        result.Select(m => m.Key).Should().Equal("ResxKeyColor", "ResxKeyColor.Green", "Second");
    }

    [Fact]
    public async Task FindAsync_WithoutRequireEnumNames_ShouldRequireOnlyValues()
    {
        WriteResx("Shared.en-US.resx", "Hello");

        var result = await FindAsync(o =>
        {
            o.EnumAssemblies = [typeof(ResxKeyShape).Assembly];
            o.EnumFilter = t => t == typeof(ResxKeyShape);
            o.RequireEnumNames = false;
        });

        result.Select(m => m.Key).Should().Equal("ResxKeyShape.Circle");
    }

    [Fact]
    public async Task FindAsync_WithApplicationAssemblies_ShouldRequireKeysUsedByReferencedLibraries()
    {
        WriteResx("Shared.en-US.resx", "Hello");

        var result = await FindAsync(o => o.ApplicationAssemblies = [typeof(MissingResxKeyFinderTests).Assembly]);

        result.Select(m => m.Key).Should().Contain(LocalizerKeys.UnsupportedMediaType);
        result.Select(m => m.Key).Should().NotContain(LocalizerKeys.DefaultErrorMessage);
    }

    #endregion

    #region Invalid input

    [Fact]
    public async Task FindAsync_WithInvalidOptions_ShouldThrow()
    {
        await FluentActions.Awaiting(() => MissingResxKeyFinder.FindAsync(null, Ct)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => MissingResxKeyFinder.FindAsync(new MissingResxKeyOptions(), Ct)).Should().ThrowAsync<MilvaDeveloperException>();
        await FluentActions.Awaiting(() => FindAsync()).Should().ThrowAsync<FileNotFoundException>();
        await FluentActions.Awaiting(() => FindAsync(o => o.ResourcesFolderPath = Path.Combine(_root, "none"))).Should().ThrowAsync<DirectoryNotFoundException>();

        WriteResx("Shared.en-US.resx", "Hello");

        await FluentActions.Awaiting(() => FindAsync(o => o.SourceFolderPath = Path.Combine(_root, "none"))).Should().ThrowAsync<DirectoryNotFoundException>();
    }

    [Fact]
    public async Task FindAsync_WithCanceledToken_ShouldThrow()
    {
        WriteResx("Shared.en-US.resx", "Hello");

        var act = () => MissingResxKeyFinder.FindAsync(new MissingResxKeyOptions { ResourcesFolderPath = _resources }, new CancellationToken(canceled: true));

        var exception = await act.Should().ThrowAsync<OperationCanceledException>();
        exception.Which.CancellationToken.IsCancellationRequested.Should().BeTrue();
    }

    #endregion

    private Task<IReadOnlyList<MissingResxKey>> FindAsync(Action<MissingResxKeyOptions> configure = null)
    {
        var options = new MissingResxKeyOptions { ResourcesFolderPath = _resources };

        configure?.Invoke(options);

        return MissingResxKeyFinder.FindAsync(options, Ct);
    }

    private void WriteResx(string relativePath, params string[] keys)
        => WriteFile(Path.Combine(_resources, relativePath), $"<root>{string.Concat(keys.Select(k => $"<data name=\"{k}\"><value>text</value></data>"))}</root>");

    private void WriteSource(string relativePath, string content) => WriteFile(Path.Combine(_source, relativePath), content);

    private static void WriteFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, content);
    }
}
