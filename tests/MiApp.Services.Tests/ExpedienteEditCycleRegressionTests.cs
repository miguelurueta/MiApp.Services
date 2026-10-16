using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Services.Service.GestorDocumental.Expedientes;
using MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using Moq;
using Xunit;

namespace MiApp.Services.Tests;

public sealed class ExpedienteEditCycleRegressionTests
{
    private const string Alias = "DA";
    private const string RequestId = "cycle-edit-test";

    [Fact]
    public async Task EditModel_PreservesContextualCycleIdentityAndPositiveInstrumentTypes()
    {
        var service = BuildService(EditRecord(),
            [Instrument(7, 1, "TRD")],
            [new CicloArchivoDto
            {
                IdCiclo = 4,
                NombreCiclo = "Archivo central",
                IdInstrumento = 7,
                IdTipoInstrumento = 1,
                TipoInstrumento = "TRD"
            }]);

        var result = await service.GetAsync(330, Alias, RequestId);

        Assert.True(result.success);
        Assert.Equal(7, result.data.Expediente.IdInstrumento);
        Assert.Equal(4, result.data.Expediente.IdCiclo);
        var cycle = Assert.Single(result.data.Ciclos);
        Assert.True(cycle.IdInstrumento > 0);
        Assert.True(cycle.IdTipoInstrumento > 0);
        Assert.Equal((7, 4, 1, "TRD"),
            (cycle.IdInstrumento, cycle.IdCiclo, cycle.IdTipoInstrumento, cycle.TipoInstrumento));
    }

    [Fact]
    public async Task EditModel_WithAmbiguousOrMissingOrganization_FailsClosed()
    {
        var service = BuildService(EditRecord() with { IdOrganigrama = null }, [], []);

        var result = await service.GetAsync(330, Alias, RequestId);

        Assert.False(result.success);
        Assert.Equal("EXPEDIENTE_EDIT_ORGANIZATION_INVALID", result.message);
        Assert.Equal(RequestId, result.meta.RequestId);
    }

    [Fact]
    public async Task EditModel_WithIncompatibleCycle_ReturnsSanitizedReferenceError()
    {
        var service = BuildService(EditRecord(),
            [Instrument(7, 1, "TRD")],
            [new CicloArchivoDto
            {
                IdCiclo = 2,
                NombreCiclo = "Archivo de gestión",
                IdInstrumento = 7,
                IdTipoInstrumento = 1,
                TipoInstrumento = "TRD"
            }]);

        var result = await service.GetAsync(330, Alias, RequestId);

        Assert.False(result.success);
        Assert.Equal("EXPEDIENTE_EDIT_REFERENCE_INVALID", result.message);
        Assert.Equal(RequestId, result.meta.RequestId);
    }

    private static ExpedienteEditModelService BuildService(
        ExpedienteEditRecord record,
        IReadOnlyList<InstrumentoArchivisticoDto> instruments,
        IReadOnlyList<CicloArchivoDto> cycles)
    {
        var repository = new Mock<IExpedienteWriteRepository>();
        repository.Setup(x => x.GetForEditAsync(330, Alias, It.IsAny<CancellationToken>()))
            .ReturnsAsync(record);
        var catalogs = new Mock<IExpedienteCatalogService>();
        catalogs.Setup(x => x.ListExpedienteTypesAsync(Alias, RequestId))
            .ReturnsAsync(Ok<IReadOnlyList<TipoExpedienteDto>>([]));
        catalogs.Setup(x => x.ListDocumentUnitTypesAsync(Alias, RequestId))
            .ReturnsAsync(Ok<IReadOnlyList<TipoUnidadDocumentalDto>>([]));
        catalogs.Setup(x => x.ListConservationUnitTypesAsync(Alias, RequestId))
            .ReturnsAsync(Ok<IReadOnlyList<UnidadConservacionDto>>([]));
        catalogs.Setup(x => x.ListFondosAsync(Alias, RequestId))
            .ReturnsAsync(Ok<IReadOnlyList<FondoDto>>([]));
        catalogs.Setup(x => x.ListOrganigramasAsync(Alias, RequestId))
            .ReturnsAsync(Ok<IReadOnlyList<OrganigramaDto>>([]));
        catalogs.Setup(x => x.ListAreasAsync(4, Alias, RequestId))
            .ReturnsAsync(Ok<IReadOnlyList<AreaOrganicaDto>>([]));
        var instrumentService = new Mock<IInstrumentoArchivisticoQueryService>();
        instrumentService.Setup(x => x.ListAsync(true, Alias, RequestId)).ReturnsAsync(Ok(instruments));
        var cycleContext = new Mock<IExpedienteCycleContextService>();
        cycleContext.Setup(x => x.ListForInstrumentsAsync(instruments, Alias, RequestId))
            .ReturnsAsync(Ok(cycles));
        var permission = new Mock<IExpedientePermissionPolicy>();
        permission.Setup(x => x.CanEdit()).Returns(true);
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(x => x.ResolveUsuarioIdOrThrow()).Returns(77);

        return new ExpedienteEditModelService(repository.Object, catalogs.Object,
            instrumentService.Object, cycleContext.Object, permission.Object,
            new ExpedienteEstadoPolicy(), new ExpedienteOwnershipPolicy(),
            new ExpedienteAutoRegistroPolicy(), currentUser.Object);
    }

    private static ExpedienteEditRecord EditRecord() => new(
        IdExpediente: 330, CodigoUnico: "EXP-330", NombreExpediente: "Expediente",
        AliasExpediente: null, EstadoExpediente: 1, EstadoPublico: 1, IdUsuarioGestion: 77,
        IdAutoRegistro: null, IdTipoExpediente: 1, IdTipoUnidadDocumental: 1,
        IdInstrumento: 7, IdCiclo: 4, IdFondo: null, IdOrganigrama: 4, IdArea: 9,
        IdSerie: 20, IdSubSerie: null, FechaExtremaInicial: new DateTime(2026, 1, 1),
        FechaExtremaFinal: null, NumeroFolios: 0, NombreResponsable: "Responsable histórico",
        IdentificacionResponsable: "9001", IdUnidadConservacion: null,
        FechaRetencionGestion: null, FechaRetencionCentral: null,
        FechaRegistro: new DateTime(2026, 1, 1));

    private static InstrumentoArchivisticoDto Instrument(int id, int typeId, string type) => new()
    {
        IdInstrumento = id,
        NombreInstrumento = $"{type} {id}",
        IdTipoInstrumento = typeId,
        TipoInstrumento = type,
        Activo = true
    };

    private static AppResponses<T> Ok<T>(T data) => new()
    {
        success = true,
        message = "OK",
        data = data,
        errors = [],
        meta = new AppMeta { Status = "success", RequestId = RequestId }
    };
}
