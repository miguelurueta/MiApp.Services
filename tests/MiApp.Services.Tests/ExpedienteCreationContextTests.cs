using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.GestorDocumental.Expedientes;
using MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace MiApp.Services.Tests;

public sealed class ExpedienteCreationContextTests
{
    [Fact]
    public async Task RestrictedScope_UsesPrimaryAreaOrganizationAndIntersectsAuthorizedAreas()
    {
        var user = User();
        var repository = new Mock<IInstrumentoArchivisticoRepository>();
        repository.Setup(x => x.GetUserPrimaryAreaAsync(77, "DA"))
            .ReturnsAsync(new UserPrimaryAreaRow
            {
                IdArea = 9, IdOrganigrama = 4, EstadoArea = 1, EstadoPublicoArea = 1
            });
        repository.Setup(x => x.GetAuthorizedAreaIdsAsync(77, 4, "DA"))
            .ReturnsAsync([9, 20]);

        var result = await new InstrumentoArchivisticoScopePolicy(user.Object, repository.Object)
            .ResolveAsync("DA");

        Assert.False(result.EsGlobal);
        Assert.Equal(4, result.IdOrganigrama);
        Assert.Equal([9, 20], result.AuthorizedAreaIds);
    }

    [Fact]
    public async Task InitialContext_DoesNotUseFirstPermittedAreaAsPrimary()
    {
        var user = User();
        var repository = new Mock<IInstrumentoArchivisticoRepository>();
        repository.Setup(x => x.GetUserPrimaryAreaAsync(77, "DA"))
            .ReturnsAsync(new UserPrimaryAreaRow
            {
                IdArea = 9, IdOrganigrama = 4, EstadoArea = 1, EstadoPublicoArea = 1
            });
        var scope = new Mock<IInstrumentoArchivisticoScopePolicy>();
        scope.Setup(x => x.ResolveAsync("DA"))
            .ReturnsAsync(new InstrumentoArchivisticoScope(false, 4, "AREAS_AUTORIZADAS", [2, 9, 20]));

        var result = await new InitialExpedienteContextResolver(user.Object, repository.Object, scope.Object)
            .ResolveAsync("DA");

        Assert.Equal(new InitialExpedienteContext(4, 9), result);
    }

    [Fact]
    public async Task CreateModel_ComposesNineCompatibleDefaults()
    {
        var catalogs = new Mock<IExpedienteCatalogService>();
        catalogs.Setup(x => x.ListExpedienteTypesAsync("DA", "req"))
            .ReturnsAsync(Ok<IReadOnlyList<TipoExpedienteDto>>([
                new() { IdTipoExpediente = 8, Nombre = "FISICO", Activo = true, RequiereUnidadConservacion = true }
            ]));
        catalogs.Setup(x => x.ListDocumentUnitTypesAsync("DA", "req"))
            .ReturnsAsync(Ok<IReadOnlyList<TipoUnidadDocumentalDto>>([
                new() { IdTipoUnidadDocumental = 2, Nombre = "SIMPLE" },
                new() { IdTipoUnidadDocumental = 1, Nombre = "COMPUESTA" }
            ]));
        catalogs.Setup(x => x.ListConservationUnitTypesAsync("DA", "req"))
            .ReturnsAsync(Ok<IReadOnlyList<UnidadConservacionDto>>([
                new() { IdTipoUnidadConservacion = 3, Nombre = "CARPETA", ActivoParaExpediente = true }
            ]));
        catalogs.Setup(x => x.ListFondosAsync("DA", "req"))
            .ReturnsAsync(Ok<IReadOnlyList<FondoDto>>([new() { IdFondo = 1, Nombre = "FONDO", Activo = true }]));
        catalogs.Setup(x => x.ListOrganigramasAsync("DA", "req"))
            .ReturnsAsync(Ok<IReadOnlyList<OrganigramaDto>>([new() { IdOrganigrama = 4, Nombre = "ORG", Activo = true }]));
        catalogs.Setup(x => x.ListAreasAsync(4, "DA", "req"))
            .ReturnsAsync(Ok<IReadOnlyList<AreaOrganicaDto>>([new() { IdArea = 9, IdOrganigrama = 4, Nombre = "AREA", Activo = true }]));
        var instruments = new Mock<IInstrumentoArchivisticoQueryService>();
        var instrumentRows = new List<InstrumentoArchivisticoDto>
        {
            new() { IdInstrumento = 7, IdTipoInstrumento = 1, TipoInstrumento = "TRD", Activo = true }
        };
        instruments.Setup(x => x.ListForCreationAsync(4, 9, "DA", "req"))
            .ReturnsAsync(Ok<IReadOnlyList<InstrumentoArchivisticoDto>>(instrumentRows));
        var cycles = new Mock<IExpedienteCycleContextService>();
        cycles.Setup(x => x.ListForInstrumentsAsync(instrumentRows, "DA", "req"))
            .ReturnsAsync(Ok<IReadOnlyList<CicloArchivoDto>>([
                new() { IdCiclo = 5, IdInstrumento = 7, IdTipoInstrumento = 1, TipoInstrumento = "TRD" },
                new() { IdCiclo = 4, IdInstrumento = 7, IdTipoInstrumento = 1, TipoInstrumento = "TRD" }
            ]));
        var scope = new Mock<IInstrumentoArchivisticoScopePolicy>();
        scope.Setup(x => x.ResolveAsync("DA"))
            .ReturnsAsync(new InstrumentoArchivisticoScope(false, 4, "AREAS_AUTORIZADAS", [9]));
        var initial = new Mock<IInitialExpedienteContextResolver>();
        initial.Setup(x => x.ResolveAsync("DA")).ReturnsAsync(new InitialExpedienteContext(4, 9));
        var user = User();
        user.Setup(x => x.HasPermission(DocuArchiPermissionsGD.GA_REGISTRA_EXPEDIENTES)).Returns(true);

        var result = await new ExpedienteCreateModelService(catalogs.Object, instruments.Object,
            cycles.Object, scope.Object, initial.Object, user.Object).GetAsync("DA", "req");

        Assert.True(result.success);
        Assert.Equal(4, result.data.Defaults.IdOrganigrama);
        Assert.Equal(9, result.data.Defaults.IdArea);
        Assert.Equal(7, result.data.Defaults.IdInstrumento);
        Assert.Equal(4, result.data.Defaults.IdCiclo);
        Assert.Equal(8, result.data.Defaults.IdTipoExpediente);
        Assert.Equal(1, result.data.Defaults.IdTipoUnidadDocumental);
        Assert.Equal(1, result.data.Defaults.IdFondo);
        Assert.Equal(3, result.data.Defaults.IdUnidadConservacion);
        Assert.NotEqual(default, result.data.Defaults.FechaExtremaInicial);
    }

    [Fact]
    public async Task Autocomplete_UsesAuthorizedAreasAndClampsLimitWithoutLoggingText()
    {
        var repository = new Mock<IExpedienteRepository>();
        repository.Setup(x => x.AutocompleteAsync(ExpedienteAutocompleteCampo.NombreExpediente,
                "contrato", 20, It.Is<IReadOnlyCollection<int>>(areas => areas.SequenceEqual(new[] { 9, 20 })), "DA"))
            .ReturnsAsync(new ExpedienteAutocompleteQueryResult([], false));
        var user = User();
        user.Setup(x => x.HasPermission(DocuArchiPermissionsGD.GA_REGISTRA_EXPEDIENTES)).Returns(true);
        var scope = new Mock<IInstrumentoArchivisticoScopePolicy>();
        scope.Setup(x => x.ResolveAsync("DA"))
            .ReturnsAsync(new InstrumentoArchivisticoScope(false, 4, "AREAS_AUTORIZADAS", [9, 20]));
        var service = new ExpedienteService(repository.Object, user.Object, scope.Object,
            Mock.Of<ILogger<ExpedienteService>>());

        var result = await service.AutocompleteAsync(new ExpedienteAutocompleteRequestDto
        {
            Campo = ExpedienteAutocompleteCampo.NombreExpediente,
            Texto = " contrato ",
            Limite = 99
        }, "DA", "req");

        Assert.True(result.success);
        Assert.Empty(result.data.Items);
        repository.VerifyAll();
    }

    private static Mock<ICurrentUserService> User()
    {
        var user = new Mock<ICurrentUserService>();
        user.Setup(x => x.ResolveUsuarioIdOrThrow()).Returns(77);
        return user;
    }

    private static AppResponses<T> Ok<T>(T data) => new()
    {
        success = true, message = "OK", data = data, errors = [],
        meta = new AppMeta { Status = "success", RequestId = "req" }
    };
}
