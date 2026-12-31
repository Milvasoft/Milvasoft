using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using Milvasoft.Components.OpenApi;
using Milvasoft.Components.OpenApi.OperationTransformers;
using Milvasoft.Components.OpenApi.SchemaTransformers;
using Milvasoft.Components.Rest.Request;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Milvasoft.UnitTests.ComponentsTests.OpenApiTests;

[Trait("OpenApi Components Unit Tests", "Milvasoft.Components.OpenApi and Swagger project unit tests.")]
public class OpenApiTransformersTests
{
    #region List request examples

    [Fact]
    public async Task AddMilvaListRequestExamples_ShouldAddExampleToListRequestAndDerivedTypes()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaListRequestExamples());

        // Assert
        var example = GetSchema(document, nameof(TransformerListRequest))["example"];
        example["pageNumber"].GetValue<int>().Should().Be(1);
        example["rowCount"].GetValue<int>().Should().Be(10);
        example["filtering"]["criterias"][0]["filterBy"].GetValue<string>().Should().Be("Id");
        example["filtering"]["criterias"][0]["value"].GetValue<int>().Should().Be(1);
        example["sorting"]["sortBy"].GetValue<string>().Should().Be("Id");
        example["aggregation"]["criterias"][0]["aggregateBy"].GetValue<string>().Should().Be("Id");
        GetSchema(document, nameof(TransformerOtherRequest))["example"].Should().BeNull();
    }

    [Fact]
    public async Task AddMilvaListRequestExamples_ShouldUseTheJsonOptionsOfTheApi()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaListRequestExamples(new ListRequest { RowCount = 5, Sorting = new SortRequest { SortBy = "Name" } }),
                                              json => json.Converters.Add(new JsonStringEnumConverter()));

        // Assert
        var example = GetSchema(document, nameof(TransformerListRequest))["example"];
        example["rowCount"].GetValue<int>().Should().Be(5);
        example["sorting"]["sortBy"].GetValue<string>().Should().Be("Name");
        example["sorting"]["type"].GetValue<string>().Should().Be("Asc");
    }

    [Fact]
    public async Task ExampleSchemaTransformer_RegisteredByType_ShouldAddDefaultExample()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddSchemaTransformer<ExampleSchemaTransformer>());

        // Assert
        GetSchema(document, nameof(TransformerListRequest))["example"]["rowCount"].GetValue<int>().Should().Be(10);
    }

    #endregion

    #region Api info

    [Fact]
    public async Task AddMilvaApiInfo_ShouldSetDocumentInfo()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaApiInfo(new OpenApiInfo
        {
            Title = "Sample API",
            Version = "2.1",
            Description = "Description",
            Contact = new OpenApiContact { Name = "Support" }
        }));

        // Assert
        document["info"]["title"].GetValue<string>().Should().Be("Sample API");
        document["info"]["version"].GetValue<string>().Should().Be("2.1");
        document["info"]["description"].GetValue<string>().Should().Be("Description");
        document["info"]["contact"]["name"].GetValue<string>().Should().Be("Support");
    }

    [Fact]
    public async Task AddMilvaApiInfo_WithoutTitleAndVersion_ShouldKeepGeneratedValuesAndNotChangeTheInstance()
    {
        // Arrange
        var info = new OpenApiInfo { Description = "Description" };

        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaApiInfo(info));

        // Assert
        document["info"]["title"].GetValue<string>().Should().NotBeNullOrWhiteSpace();
        document["info"]["version"].GetValue<string>().Should().NotBeNullOrWhiteSpace();
        document["info"]["description"].GetValue<string>().Should().Be("Description");
        info.Title.Should().BeNull();
        info.Version.Should().BeNull();
    }

    [Fact]
    public void AddMilvaApiInfo_WithNullInfo_ShouldThrow()
    {
        var act = () => new OpenApiOptions().AddMilvaApiInfo(null);

        act.Should().Throw<ArgumentNullException>();
    }

    #endregion

    #region Request headers

    [Fact]
    public async Task AddMilvaTransformers_WithoutOptions_ShouldKeepDefaultHeaders()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaTransformers());

        // Assert
        AssertDefaultHeaders(document);
    }

    [Fact]
    public async Task RequestHeaderTransformer_RegisteredByType_ShouldKeepDefaultHeaders()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddOperationTransformer<RequestHeaderTransformer>());

        // Assert
        AssertDefaultHeaders(document);
    }

    [Fact]
    public async Task AddMilvaTransformers_WithOptions_ShouldUseThem()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaTransformers(headers =>
        {
            headers.DefaultLanguage = "en-US";
            headers.ExcludedControllerNamePrefixes = ["transformer"];
        }));

        // Assert
        GetParameters(document, "/transformer").Should().BeEmpty();
        var language = GetParameters(document, "/weather").Single(p => p["name"].GetValue<string>() == "Accept-Language");
        language["description"].GetValue<string>().Should().Be("The lang iso code of system. (e.g. en-US)");
        language["schema"]["default"].GetValue<string>().Should().Be("en-US");
    }

    [Fact]
    public async Task AddMilvaTransformers_WithoutDefaultLanguage_ShouldNotDocumentADefault()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaTransformers(headers =>
        {
            headers.DefaultLanguage = null;
            headers.ExcludedControllerNamePrefixes = null;
        }));

        // Assert
        var language = GetParameters(document, "/weather").Single(p => p["name"].GetValue<string>() == "Accept-Language");
        language["description"].GetValue<string>().Should().Be("The lang iso code of system.");
        language["schema"]["default"].Should().BeNull();
    }

    private static void AssertDefaultHeaders(JsonNode document)
    {
        var parameters = GetParameters(document, "/transformer");
        parameters.Select(p => p["name"].GetValue<string>()).Should().Equal("Accept-Language", "M-Metadata");
        parameters[0]["description"].GetValue<string>().Should().Be("The lang iso code of system. (e.g. tr-TR)");
        parameters[0]["schema"]["default"].GetValue<string>().Should().Be("tr-TR");
        GetParameters(document, "/weather").Should().BeEmpty();
    }

    #endregion

    #region Enums

    [Fact]
    public async Task AddMilvaTransformers_WithNullableEnum_ShouldKeepTheNumberSchema()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaTransformers());

        // Assert
        var schema = GetSchema(document, nameof(TransformerStatus));
        schema["type"].GetValue<string>().Should().Be("integer");
        schema["enum"].Should().BeNull();
    }

    [Fact]
    public async Task NullableEnumSchemaTransformer_AfterTheMilvaTransformers_ShouldListTheValuesOfANullableEnum()
    {
        // Act
        var document = await GetDocumentAsync(options => options.AddMilvaTransformers().AddSchemaTransformer<NullableEnumSchemaTransformer>());

        // Assert
        var schema = GetSchema(document, nameof(TransformerStatus));
        schema["type"].GetValue<string>().Should().Be("string");
        schema["enum"].AsArray().Select(v => v.GetValue<string>()).Should().Equal("1 -> Active", "2 -> Passive");
    }

    #endregion

    #region Setup

    public record TransformerListRequest : ListRequest
    {
        public string Search { get; set; }
    }

    public class TransformerOtherRequest
    {
        public string Name { get; set; }
        public TransformerStatus? Status { get; set; }
    }

    public enum TransformerStatus
    {
        Active = 1,
        Passive = 2,
    }

    [ApiController]
    [Route("transformer")]
    public class TransformerController : ControllerBase
    {
        [HttpPost]
        public IActionResult List(TransformerListRequest request) => Ok(request);

        [HttpPut]
        public IActionResult Other(TransformerOtherRequest request) => Ok(request);
    }

    [ApiController]
    [Route("weather")]
    public class WeatherController : ControllerBase
    {
        [HttpPost]
        public IActionResult Get() => Ok();
    }

    private sealed class ControllerTypes(params Type[] types) : ApplicationPart, IApplicationPartTypeProvider
    {
        public override string Name => nameof(ControllerTypes);

        public IEnumerable<TypeInfo> Types => types.Select(t => t.GetTypeInfo());
    }

    private sealed class NestedControllerFeatureProvider : ControllerFeatureProvider
    {
        protected override bool IsController(TypeInfo typeInfo) => typeInfo.IsAssignableTo(typeof(ControllerBase));
    }

    /// <summary>
    /// Runs a small API on a free local port and returns its OpenAPI document.
    /// </summary>
    private static async Task<JsonNode> GetDocumentAsync(Action<OpenApiOptions> configure, Action<System.Text.Json.JsonSerializerOptions> configureJson = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ApplicationName = typeof(OpenApiTransformersTests).Assembly.GetName().Name });

        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.Services.ConfigureHttpJsonOptions(o => configureJson?.Invoke(o.SerializerOptions));
        builder.Services.AddOpenApi("v1", configure);
        builder.Services.AddControllers().ConfigureApplicationPartManager(manager =>
        {
            manager.ApplicationParts.Clear();
            manager.ApplicationParts.Add(new ControllerTypes(typeof(TransformerController), typeof(WeatherController)));
            manager.FeatureProviders.Clear();
            manager.FeatureProviders.Add(new NestedControllerFeatureProvider());
        });

        await using var app = builder.Build();

        app.MapControllers();
        app.MapOpenApi();

        await app.StartAsync(cancellationToken);

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>().Addresses.Single();

        using var client = new HttpClient();

        var document = JsonNode.Parse(await client.GetStringAsync($"{address}/openapi/v1.json", cancellationToken));

        await app.StopAsync(cancellationToken);

        return document;
    }

    private static JsonNode GetSchema(JsonNode document, string name) => document["components"]["schemas"][name];

    private static List<JsonNode> GetParameters(JsonNode document, string path) => [.. document["paths"][path]["post"]["parameters"]?.AsArray() ?? []];

    #endregion
}
