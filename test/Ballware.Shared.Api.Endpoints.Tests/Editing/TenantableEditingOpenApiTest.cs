using System.Net;
using System.Text.Json;
using Ballware.Shared.Api.Endpoints.Tests.Utils;
using Ballware.Shared.Authorization;
using Ballware.Shared.Data.Repository;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Moq;
using Quartz;

namespace Ballware.Shared.Api.Endpoints.Tests.Editing;

[TestFixture]
public class TenantableEditingOpenApiTest : ApiMappingBaseTest
{
    private string ExpectedApplication { get; } = "test";
    private string ExpectedEntity { get; } = "fakeentity";

    private Mock<ISchedulerFactory> SchedulerFactoryMock { get; set; } = null!;
    private Mock<IFileStorageProvider> StorageProviderMock { get; set; } = null!;
    private Mock<IPrincipalUtils> PrincipalUtilsMock { get; set; } = null!;
    private Mock<ITenantRightsChecker> TenantRightsCheckerMock { get; set; } = null!;
    private Mock<IAuthorizationMetadataProvider> AuthorizationMetaProviderMock { get; set; } = null!;
    private Mock<IEntityRightsChecker> EntityRightsCheckerMock { get; set; } = null!;
    private Mock<IJobMetadataProvider> JobProviderMock { get; set; } = null!;
    private Mock<IExportMetadataProvider> ExportProviderMock { get; set; } = null!;
    private Mock<ITenantableRepository<TenantableFakeEntity>> RepositoryMock { get; set; } = null!;

    private HttpClient Client { get; set; } = null!;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        SchedulerFactoryMock = new Mock<ISchedulerFactory>();
        StorageProviderMock = new Mock<IFileStorageProvider>();
        PrincipalUtilsMock = new Mock<IPrincipalUtils>();
        TenantRightsCheckerMock = new Mock<ITenantRightsChecker>();
        AuthorizationMetaProviderMock = new Mock<IAuthorizationMetadataProvider>();
        EntityRightsCheckerMock = new Mock<IEntityRightsChecker>();
        JobProviderMock = new Mock<IJobMetadataProvider>();
        ExportProviderMock = new Mock<IExportMetadataProvider>();
        RepositoryMock = new Mock<ITenantableRepository<TenantableFakeEntity>>();

        Client = await CreateApplicationClientAsync("metaApi", services =>
        {
            services.AddSingleton(SchedulerFactoryMock.Object);
            services.AddSingleton(StorageProviderMock.Object);
            services.AddSingleton(PrincipalUtilsMock.Object);
            services.AddSingleton(TenantRightsCheckerMock.Object);
            services.AddSingleton(AuthorizationMetaProviderMock.Object);
            services.AddSingleton(EntityRightsCheckerMock.Object);
            services.AddSingleton(JobProviderMock.Object);
            services.AddSingleton(ExportProviderMock.Object);
            services.AddSingleton(RepositoryMock.Object);
            services.AddSingleton<EditingEndpointBuilderFactory>();

            services.AddEndpointsApiExplorer();
            services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("meta", new OpenApiInfo
                {
                    Title = "ballware editing api test",
                    Version = "v1"
                });
            });
        }, app =>
        {
            app.UseSwagger();

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapTenantableEditingApi<TenantableFakeEntity>("fakeentity", ExpectedApplication, ExpectedEntity, "FakeEntity", "FakeEntity");
            });
        });
    }

    [Test]
    public async Task ExportUrl_request_body_is_form_map()
    {
        var response = await Client.GetAsync("/swagger/meta/swagger.json");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var schemas = document.RootElement
            .GetProperty("paths")
            .GetProperty("/fakeentity/exporturl")
            .GetProperty("post")
            .GetProperty("requestBody")
            .GetProperty("content")
            .GetProperty("application/x-www-form-urlencoded")
            .GetProperty("schema");

        Assert.That(schemas.GetProperty("type").GetString(), Is.EqualTo("object"));

        var additionalProperties = schemas.GetProperty("additionalProperties");

        Assert.That(additionalProperties.GetProperty("type").GetString(), Is.EqualTo("array"));
        Assert.That(additionalProperties.GetProperty("items").GetProperty("type").GetString(), Is.EqualTo("string"));
    }

    [Test]
    public async Task Document_has_no_key_value_pair_component()
    {
        var response = await Client.GetAsync("/swagger/meta/swagger.json");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var components = document.RootElement.GetProperty("components");

        var schemaNames = components.TryGetProperty("schemas", out var schemas)
            ? schemas.EnumerateObject().Select(p => p.Name).ToList()
            : new List<string>();

        Assert.That(schemaNames, Has.None.Contains("KeyValuePair`2"));
        Assert.That(schemaNames.Any(name => name.Contains("KeyValuePair")), Is.False);
    }
}
