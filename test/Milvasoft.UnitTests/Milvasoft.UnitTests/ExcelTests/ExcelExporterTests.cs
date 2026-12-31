using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Attributes.Annotations;
using Milvasoft.Components.Excel;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;
using Milvasoft.Types.Classes;
using Moq;
using System.ComponentModel;
using System.Globalization;
using System.IO.Compression;

namespace Milvasoft.UnitTests.ExcelTests;

[Trait("Components Excel Unit Tests", "Milvasoft.Components.Excel project unit tests.")]
public class ExcelExporterTests
{
    private enum Color
    {
        Red,
        Green
    }

    private sealed record Category(int Id, string Name);

    private sealed record Secret(string Token);

    private sealed class Product
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public decimal Price { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsActive { get; set; }
        public Color Color { get; set; }
        public Category Category { get; set; }
        public List<string> Tags { get; set; }

        [Browsable(false)]
        public string NotBrowsable { get; set; } = "hidden-1";

        [Mask]
        public string Masked { get; set; } = "hidden-2";

        [HideByRole("admin")]
        public string HiddenByRole { get; set; } = "hidden-3";
    }

    private static Product CreateProduct() => new()
    {
        Id = 1,
        Name = "Pencil",
        Price = 12.5m,
        CreatedAt = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc),
        IsActive = true,
        Color = Color.Green,
        Category = new Category(3, "Office"),
        Tags = ["a", "b"]
    };

    #region Formula texts

    [Theory]
    [InlineData("=1+1")]
    [InlineData("=HYPERLINK(\"http://example.com\",\"x\")")]
    [InlineData("+1")]
    [InlineData("-1+1")]
    [InlineData("@SUM(A1)")]
    [InlineData("\t=1+1")]
    [InlineData("'quoted")]
    public void Export_WithTextThatLooksLikeAFormula_ShouldWriteItAsText(string text)
    {
        // Act
        using var stream = new ExcelExporter().Export([new { Value = text }]);

        // Assert
        var sheetXml = ReadEntry(stream, "xl/worksheets/sheet1.xml");
        sheetXml.Should().NotContain("<x:f>").And.NotContain("<f>");

        using var workbook = new XLWorkbook(stream);
        var cell = workbook.Worksheet(1).Cell(2, 1);
        cell.HasFormula.Should().BeFalse();
        cell.DataType.Should().Be(XLDataType.Text);
        cell.GetText().Should().Be(text);
        cell.Style.IncludeQuotePrefix.Should().BeTrue();
    }

    [Fact]
    public void Export_WithHeaderThatLooksLikeAFormula_ShouldWriteItAsText()
    {
        // Act
        using var workbook = Open(new ExcelExporter().Export(["x"], [new ExcelColumn<string>("=1+1", v => v)]));

        // Assert
        var cell = workbook.Worksheet(1).Cell(1, 1);
        cell.HasFormula.Should().BeFalse();
        cell.GetText().Should().Be("=1+1");
        cell.Style.IncludeQuotePrefix.Should().BeTrue();
    }

    [Fact]
    public void Export_WithOrdinaryText_ShouldNotAddQuotePrefix()
    {
        // Act
        using var workbook = Open(new ExcelExporter().Export([new { Value = "a=b" }]));

        // Assert
        workbook.Worksheet(1).Cell(2, 1).Style.IncludeQuotePrefix.Should().BeFalse();
    }

    #endregion

    #region Columns and values

    [Fact]
    public void Export_ShouldWriteTypedCells()
    {
        // Act
        using var workbook = Open(new ExcelExporter().Export([CreateProduct()]));

        // Assert
        var sheet = workbook.Worksheet(1);

        sheet.Row(1).CellsUsed().Select(c => c.GetText()).Should().Equal("Id", "Name", "Price", "CreatedAt", "IsActive", "Color", "Category", "Tags");
        sheet.Cell(1, 1).Style.Font.Bold.Should().BeTrue();
        sheet.Cell(2, 1).GetDouble().Should().Be(1);
        sheet.Cell(2, 3).DataType.Should().Be(XLDataType.Number);
        sheet.Cell(2, 3).GetDouble().Should().Be(12.5);
        sheet.Cell(2, 4).DataType.Should().Be(XLDataType.DateTime);
        sheet.Cell(2, 4).GetDateTime().Should().Be(new DateTime(2026, 3, 4, 5, 6, 7));
        sheet.Cell(2, 4).Style.NumberFormat.Format.Should().Be("yyyy-MM-dd HH:mm:ss");
        sheet.Cell(2, 5).GetText().Should().Be("Yes");
        sheet.Cell(2, 6).GetText().Should().Be("Green");
        sheet.Cell(2, 7).GetText().Should().Be("Office");
        sheet.Cell(2, 8).GetText().Should().Be("a, b");
    }

    [Fact]
    public void Export_WithLocalizer_ShouldLocalizeEnumsAndBooleans()
    {
        // Arrange
        var localizer = new Mock<IMilvaLocalizer>();
        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedValue(key, $"[{key}]", true));

        // Act
        using var workbook = Open(new ExcelExporter(localizer.Object).Export([CreateProduct()]));

        // Assert
        workbook.Worksheet(1).Cell(2, 5).GetText().Should().Be("[Yes]");
        workbook.Worksheet(1).Cell(2, 6).GetText().Should().Be("[Color.Green]");
    }

    [Fact]
    public void Export_WithUnusualValues_ShouldKeepTheWorkbookReadable()
    {
        // Arrange
        object[] values =
        [
            DateTime.MinValue,
            double.NaN,
            long.MaxValue,
            new string('a', 40_000),
            "control\u0001character",
            new Secret("hidden-value"),
            TimeSpan.FromHours(-1),
            new DateOnly(2026, 1, 2),
            new DateTimeOffset(2026, 1, 2, 3, 0, 0, TimeSpan.FromHours(3))
        ];
        var columns = values.Select((v, i) => new ExcelColumn<int>($"C{i}", _ => values[i])).ToList();

        // Act
        using var workbook = Open(new ExcelExporter().Export([0], columns));

        // Assert
        var row = workbook.Worksheet(1).Row(2);

        row.Cell(1).GetText().Should().Be("0001-01-01 00:00:00");
        row.Cell(2).GetText().Should().Be("NaN");
        row.Cell(3).GetText().Should().Be("9223372036854775807");
        row.Cell(4).GetText().Should().HaveLength(32_767);
        row.Cell(5).GetText().Should().StartWith("control").And.EndWith("character");
        row.Cell(6).IsEmpty().Should().BeTrue();
        row.Cell(7).GetText().Should().Be("-01:00:00");
        row.Cell(8).GetDateTime().Should().Be(new DateTime(2026, 1, 2));
        row.Cell(9).GetDateTime().Should().Be(new DateTime(2026, 1, 2, 0, 0, 0));
    }

    [Fact]
    public void Export_WithColumnNumberFormat_ShouldApplyIt()
    {
        // Act
        using var workbook = Open(new ExcelExporter().Export([CreateProduct()], [new ExcelColumn<Product>("Price", p => p.Price, "#,##0.00")]));

        // Assert
        workbook.Worksheet(1).Cell(2, 1).Style.NumberFormat.Format.Should().Be("#,##0.00");
    }

    [Fact]
    public void Export_WithExcludedProperties_ShouldSkipThem()
    {
        // Arrange
        var options = new ExcelExportOptions { ExcludedProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "id", "Tags" } };

        // Act
        using var workbook = Open(new ExcelExporter().Export([CreateProduct()], options: options));

        // Assert
        workbook.Worksheet(1).Row(1).CellsUsed().Select(c => c.GetText()).Should().Equal("Name", "Price", "CreatedAt", "IsActive", "Color", "Category");
    }

    [Fact]
    public void Export_WithEmptyList_ShouldWriteOnlyTheHeader()
    {
        // Act
        using var workbook = Open(new ExcelExporter().Export(new List<Product>()));

        // Assert
        workbook.Worksheet(1).LastRowUsed().RowNumber().Should().Be(1);
    }

    [Theory]
    [InlineData(null, "Sheet1")]
    [InlineData("  ", "Sheet1")]
    [InlineData("a/b:c", "a b c")]
    [InlineData("History", "History_")]
    [InlineData("'quoted'", "quoted")]
    [InlineData("0123456789012345678901234567890123456789", "0123456789012345678901234567890")]
    public void Export_WithSheetName_ShouldMakeItValid(string name, string expected)
    {
        // Act
        using var workbook = Open(new ExcelExporter().Export(["x"], options: new ExcelExportOptions { SheetName = name }));

        // Assert
        workbook.Worksheet(1).Name.Should().Be(expected);
        workbook.Worksheet(1).Cell(2, 1).GetText().Should().Be("x");
    }

    #endregion

    #region Row limit

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Export_WithMoreRowsThanTheLimit_ShouldThrow(bool materialized)
    {
        // Arrange
        var items = Enumerable.Range(0, 100).Where(_ => true);

        if (materialized)
            items = items.ToList();

        // Act
        Action act = () => new ExcelExporter().Export(items, options: new ExcelExportOptions { MaxRowCount = 2 });

        // Assert
        act.Should().Throw<MilvaUserFriendlyException>().Which.ExceptionObject.Should().Equal(2);
    }

    [Fact]
    public void Export_WithRowsAtTheLimit_ShouldExportAllAndEnumerateOnce()
    {
        // Arrange
        var enumerationCount = 0;

        IEnumerable<string> Items()
        {
            enumerationCount++;
            yield return "a";
            yield return "b";
        }

        // Act
        using var workbook = Open(new ExcelExporter().Export(Items(), options: new ExcelExportOptions { MaxRowCount = 2 }));

        // Assert
        workbook.Worksheet(1).LastRowUsed().RowNumber().Should().Be(3);
        enumerationCount.Should().Be(1);
    }

    #endregion

    #region List response

    private sealed class Order
    {
        public string Code { get; set; }
        public string Currency { get; set; }
        public decimal Amount { get; set; }
        public string Title { get; set; }
        public string Note { get; set; }
        public string Internal { get; set; }
    }

    [Fact]
    public void Export_WithListResponseMetadata_ShouldFollowTheMetadata()
    {
        // Arrange
        var response = ListResponse<Order>.Success(
        [
            new Order { Code = "A1", Currency = "EUR", Amount = 10m, Title = "x", Internal = "hidden-value" },
            new Order { Code = null, Currency = "EUR", Amount = 20m, Title = "x" }
        ]);

        response.Metadatas =
        [
            new() { Name = "code", LocalizedName = "Kod" },
            new() { Name = "amount", LocalizedName = "Tutar", DisplayFormat = "{Amount} {Currency}" },
            new() { Name = "title", LocalizedName = "Title", DisplayFormat = "{{Code}} - {{Currency}}", DefaultValue = "-" },
            new() { Name = "note", LocalizedName = "Note", DefaultValue = "none" },
            new() { Name = "internal", LocalizedName = "Internal", Display = false },
        ];

        // Act
        using var workbook = Open(new ExcelExporter().Export(response));

        // Assert
        var sheet = workbook.Worksheet(1);

        sheet.Row(1).CellsUsed().Select(c => c.GetText()).Should().Equal("Kod", "Tutar", "Title", "Note");
        sheet.Cell(2, 1).GetText().Should().Be("A1");
        sheet.Cell(2, 2).GetDouble().Should().Be(10);
        sheet.Cell(2, 3).GetText().Should().Be("A1 - EUR");
        sheet.Cell(2, 4).GetText().Should().Be("none");
        sheet.Cell(3, 3).GetText().Should().Be("-");
    }

    [Fact]
    public void Export_WithListResponseWithoutMetadata_ShouldUseTheProperties()
    {
        // Act
        using var workbook = Open(new ExcelExporter().Export(ListResponse<Order>.Success([new Order { Code = "A1" }])));

        // Assert
        workbook.Worksheet(1).Row(1).CellsUsed().Should().HaveCount(6);
        workbook.Worksheet(1).Cell(2, 1).GetText().Should().Be("A1");
    }

    #endregion

    #region Values as text

    // Public, because the response is passed as dynamic.
    public sealed class Invoice
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public int Count { get; set; }
        public decimal? Amount { get; set; }
        public bool IsPaid { get; set; }
        public DayOfWeek Day { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTimeOffset? PaidAt { get; set; }
        public string Customer { get; set; }
        public string Note { get; set; }
    }

    [Fact]
    public void WriteValuesAsText_ShouldBeOffByDefault() => new ExcelExportOptions().WriteValuesAsText.Should().BeFalse();

    [Theory]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    public void Export_WithTheContractOfAnApplication_ShouldWriteTheTextsOfTheValues(string culture)
    {
        // Arrange: the same configuration is documented in docs/ai/components-excel.md.
        var localizer = new Mock<IMilvaLocalizer>();
        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedValue(key, $"[{key}]", true));
        IExcelExporter exporter = new ExcelExporter(localizer.Object);
        var options = new ExcelExportOptions { SheetName = "Invoices", WriteValuesAsText = true, ColumnWidthSampleSize = int.MaxValue };
        options.ExcludedProperties.Add("Id");

        var invoice = new Invoice
        {
            Id = 5,
            Code = "=1+1",
            Count = 3,
            Amount = 12.5m,
            IsPaid = true,
            Day = DayOfWeek.Friday,
            CreatedAt = new DateTime(2026, 3, 4, 5, 6, 7),
            PaidAt = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(3)),
        };
        var names = new[] { "Id", "Code", "Count", "Amount", "IsPaid", "Day", "CreatedAt", "PaidAt", "Customer", "Note" };
        var response = ListResponse<Invoice>.Success([invoice, new Invoice()]);
        response.Metadatas = [.. names.Select(n => new ResponseDataMetadata { Name = n, LocalizedName = $"L-{n}" })];
        response.Metadatas.Find(m => m.Name == "Count").DisplayFormat = "{Count} x {Day}";
        response.Metadatas.Find(m => m.Name == "Amount").DisplayFormat = "{Amount} EUR";
        response.Metadatas.Find(m => m.Name == "Customer").DisplayFormat = "{Customer.Name}";
        response.Metadatas.Find(m => m.Name == "Customer").DefaultValue = "-";
        response.Metadatas.Find(m => m.Name == "Note").DefaultValue = "none";

        var previousCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

        try
        {
            // Act: an application that only knows the response as IHasMetadata.
            IHasMetadata queryResponse = response;

            foreach (var metadata in queryResponse.Metadatas.Where(m => string.IsNullOrWhiteSpace(m.DisplayFormat)))
                metadata.DefaultValue = null;

            MemoryStream stream = exporter.Export((dynamic)queryResponse, options);

            // Assert
            using var workbook = Open(stream);
            var sheet = workbook.Worksheet(1);

            sheet.Row(1).CellsUsed().Select(c => c.GetText()).Should().Equal(names.Skip(1).Select(n => $"L-{n}"));
            sheet.Row(2).Cells(1, 9).Select(c => c.GetString()).Should().Equal("=1+1", "3 x Friday", invoice.Amount.ToString(), "True", "Friday",
                                                                               invoice.CreatedAt.ToString(), invoice.PaidAt.ToString(), "-", "");
            sheet.Row(2).CellsUsed().Should().OnlyContain(c => c.DataType == XLDataType.Text && !c.HasFormula);
            sheet.Cell(2, 6).Style.NumberFormat.Format.Should().Be("yyyy-MM-dd HH:mm:ss");
            sheet.Cell(3, 3).GetString().Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    #endregion

    [Fact]
    public void ExportTo_ShouldWriteIntoTheDestination()
    {
        // Arrange
        using var destination = new MemoryStream();

        // Act
        new ExcelExporter().ExportTo(destination, ["x"]);

        // Assert
        destination.Position = 0;
        using var workbook = new XLWorkbook(destination);
        workbook.Worksheet(1).Cell(2, 1).GetText().Should().Be("x");
    }

    [Fact]
    public void AddMilvaExcelExporter_ShouldRegisterTheExporterWithItsOptions()
    {
        // Arrange
        using var provider = new ServiceCollection().AddMilvaExcelExporter(o => o.SheetName = "Configured").BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        using var workbook = Open(scope.ServiceProvider.GetRequiredService<IExcelExporter>().Export(["x"]));

        // Assert
        workbook.Worksheet(1).Name.Should().Be("Configured");
    }

    private static XLWorkbook Open(MemoryStream stream)
    {
        using (stream)
            return new XLWorkbook(stream);
    }

    private static string ReadEntry(MemoryStream stream, string name)
    {
        string content;

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        using (var reader = new StreamReader(archive.GetEntry(name).Open()))
            content = reader.ReadToEnd();

        stream.Position = 0;

        return content;
    }
}
