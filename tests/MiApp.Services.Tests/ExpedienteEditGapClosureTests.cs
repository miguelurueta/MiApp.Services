using System.Reflection;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Services.Service.GestorDocumental.Expedientes;
using MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace MiApp.Services.Tests;

public sealed class ExpedienteEditGapClosureTests
{
    private static readonly DateTime Version = new(2026, 10, 11, 12, 0, 0, DateTimeKind.Unspecified);

    [Fact]
    public void EditModelMapping_ExposesPersistedTextualResponsible()
    {
        var mapper = typeof(ExpedienteEditModelService).GetMethod(
            "ToDto", BindingFlags.Static | BindingFlags.NonPublic);

        var dto = Assert.IsType<ExpedienteEditDetalleDto>(mapper!.Invoke(null, [Record()]));

        Assert.Equal("Responsable histórico", dto.NombreResponsable);
        Assert.Equal("9001", dto.IdentificacionResponsable);
    }

    [Fact]
    public async Task Edit_NormalizesAndPersistsFreeTextResponsible()
    {
        var repository = BaseRepository();
        ExpedienteEditCommand? captured = null;
        repository.Setup(x => x.UpdateAsync(It.IsAny<ExpedienteEditCommand>(), "DA",
                It.IsAny<CancellationToken>()))
            .Callback<ExpedienteEditCommand, string, CancellationToken>((command, _, _) => captured = command)
            .ReturnsAsync(new ExpedienteEditResult(12, "EXP-12", true));

        var result = await BuildEditUseCase(repository.Object).ExecuteAsync(
            12, EditRequest("  Responsable nuevo  ", " 8002 "), "127.0.0.1", "req-edit");

        Assert.True(result.success);
        Assert.Equal("Responsable nuevo", captured!.ResponsibleName);
        Assert.Equal("8002", captured.ResponsibleIdentification);
        Assert.Equal("EXP-12", captured.CodigoUnico);
    }

    [Fact]
    public async Task Edit_AllowsClearingOptionalResponsibleText()
    {
        var repository = BaseRepository();
        ExpedienteEditCommand? captured = null;
        repository.Setup(x => x.UpdateAsync(It.IsAny<ExpedienteEditCommand>(), "DA",
                It.IsAny<CancellationToken>()))
            .Callback<ExpedienteEditCommand, string, CancellationToken>((command, _, _) => captured = command)
            .ReturnsAsync(new ExpedienteEditResult(12, "EXP-12", true));

        var result = await BuildEditUseCase(repository.Object).ExecuteAsync(
            12, EditRequest(" ", null), "127.0.0.1", "req-clear");

        Assert.True(result.success);
        Assert.Null(captured!.ResponsibleName);
        Assert.Null(captured.ResponsibleIdentification);
    }

    [Theory]
    [InlineData("Solo nombre", null, "Solo nombre", null)]
    [InlineData(null, "9002", null, "9002")]
    [InlineData(null, null, null, null)]
    public async Task Edit_TreatsEachResponsibleTextAsIndependentlyOptional(
        string? name, string? identification, string? expectedName, string? expectedIdentification)
    {
        var repository = BaseRepository();
        ExpedienteEditCommand? captured = null;
        repository.Setup(x => x.UpdateAsync(It.IsAny<ExpedienteEditCommand>(), "DA",
                It.IsAny<CancellationToken>()))
            .Callback<ExpedienteEditCommand, string, CancellationToken>((command, _, _) => captured = command)
            .ReturnsAsync(new ExpedienteEditResult(12, "EXP-12", true));

        var result = await BuildEditUseCase(repository.Object).ExecuteAsync(
            12, EditRequest(name, identification), "127.0.0.1", "req-optional");

        Assert.True(result.success);
        Assert.Equal(expectedName, captured!.ResponsibleName);
        Assert.Equal(expectedIdentification, captured.ResponsibleIdentification);
    }

    [Fact]
    public async Task Creation_PassesTextWithoutRelationalLookup()
    {
        var currentUser = CurrentUser();
        currentUser.Setup(x => x.HasPermission(It.IsAny<string>())).Returns(true);
        var scope = new Mock<IInstrumentoArchivisticoScopePolicy>();
        scope.Setup(x => x.ResolveAsync("DA"))
            .ReturnsAsync(new InstrumentoArchivisticoScope(true, null, "GLOBAL"));
        var retention = new Mock<MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos.IInstrumentoArchivisticoRetencionRepository>();
        retention.Setup(x => x.GetInstrumentAsync(1, "DA"))
            .ReturnsAsync(new MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos.InstrumentoRetencionInstrumentRow
                { IdInstrumento = 1, IdTipoInstrumento = 1, EstadoInstrumento = 1 });
        retention.Setup(x => x.GetSeriesRetentionAsync(1, 1, "DA"))
            .ReturnsAsync(new MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos.InstrumentoRetencionConfigurationRow
                { IdSerie = 1, TiempoRetencionGestion = 1, TiempoRetencionCentral = 1 });
        var repository = new Mock<IExpedienteWriteRepository>();
        repository.Setup(x => x.ResolveLookupAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(),
                It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<int>(), "DA", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Lookup());
        ExpedienteWriteCommand? captured = null;
        repository.Setup(x => x.CreateAsync(It.IsAny<ExpedienteWriteCommand>(), "DA",
                It.IsAny<Func<ExpedienteWriteResult, CancellationToken, Task<string>>>(),
                It.IsAny<Func<string, CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Callback<ExpedienteWriteCommand, string,
                Func<ExpedienteWriteResult, CancellationToken, Task<string>>,
                Func<string, CancellationToken, Task>, CancellationToken>((command, _, _, _, _) => captured = command)
            .ReturnsAsync(new ExpedienteWriteResult(12, 1, "26-1-7-1", "EXP-12", 1, "ruta"));
        var useCase = new CrearExpedienteUseCase(currentUser.Object, scope.Object, retention.Object,
            repository.Object, Mock.Of<IExpedienteIndiceXmlInitializer>(),
            Mock.Of<ILogger<CrearExpedienteUseCase>>());

        var result = await useCase.ExecuteAsync(CreateRequest(), "127.0.0.1", "req-create");

        Assert.True(result.success);
        Assert.Equal("Responsable", captured!.ResponsibleName);
        Assert.Equal("123", captured.ResponsibleIdentification);
    }

    private static Mock<IExpedienteWriteRepository> BaseRepository()
    {
        var repository = new Mock<IExpedienteWriteRepository>();
        repository.Setup(x => x.GetForEditAsync(12, "DA", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Record());
        repository.Setup(x => x.ResolveLookupAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(),
                It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<int>(), "DA", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Lookup());
        return repository;
    }

    private static EditarExpedienteUseCase BuildEditUseCase(IExpedienteWriteRepository repository)
    {
        var permission = new Mock<IExpedientePermissionPolicy>();
        permission.Setup(x => x.CanEdit()).Returns(true);
        var scope = new Mock<IInstrumentoArchivisticoScopePolicy>();
        scope.Setup(x => x.ResolveAsync("DA"))
            .ReturnsAsync(new InstrumentoArchivisticoScope(true, null, "GLOBAL"));
        var retention = new Mock<IExpedienteRetencionService>();
        retention.Setup(x => x.CalculateAsync(It.IsAny<EditarExpedienteRequestDto>(), "DA"))
            .ReturnsAsync(((DateTime?)null, (DateTime?)null, (string?)null));
        return new EditarExpedienteUseCase(CurrentUser().Object, scope.Object, repository,
            new ExpedienteUpdateValidator(), permission.Object, new ExpedienteEstadoPolicy(),
            new ExpedienteOwnershipPolicy(), new ExpedienteAutoRegistroPolicy(), retention.Object,
            Mock.Of<ILogger<EditarExpedienteUseCase>>());
    }

    private static Mock<ICurrentUserService> CurrentUser()
    {
        var current = new Mock<ICurrentUserService>();
        current.Setup(x => x.ResolveUsuarioIdOrThrow()).Returns(7);
        current.Setup(x => x.ResolveAliasOrThrow()).Returns("DA");
        current.Setup(x => x.ResolveLoginOrThrow()).Returns("USER");
        current.Setup(x => x.GetClaimValue(DocuArchiClaimTypes.empresaId)).Returns("1");
        return current;
    }

    private static EditarExpedienteRequestDto EditRequest(string? name, string? identification) => new()
    {
        NombreExpediente = "Expediente", IdTipoExpediente = 1, IdTipoUnidadDocumental = 1,
        IdInstrumento = 1, IdCiclo = 1, IdOrganigrama = 5, IdArea = 46, IdSerie = 2,
        FechaExtremaInicial = new DateTime(2026, 1, 1), NombreResponsable = name,
        IdentificacionResponsable = identification,
        RowVersion = ExpedienteRowVersionCodec.Encode(Version)
    };

    private static CrearExpedienteRequestDto CreateRequest() => new()
    {
        NombreExpediente = "Expediente", IdTipoExpediente = 1, IdTipoUnidadDocumental = 1,
        IdInstrumento = 1, IdCiclo = 1, IdOrganigrama = 5, IdArea = 46, IdSerie = 1,
        FechaExtremaInicial = new DateTime(2026, 1, 1),
        NombreResponsable = " Responsable ", IdentificacionResponsable = " 123 "
    };

    private static ExpedienteEditRecord Record() => new(
        IdExpediente: 12, CodigoUnico: "EXP-12", NombreExpediente: "Expediente",
        AliasExpediente: null, EstadoExpediente: 1, EstadoPublico: 0, IdUsuarioGestion: 7,
        IdAutoRegistro: null, IdTipoExpediente: 1, IdTipoUnidadDocumental: 1,
        IdInstrumento: 1, IdCiclo: 1, IdFondo: null, IdOrganigrama: 5, IdArea: 46,
        IdSerie: 2, IdSubSerie: null, FechaExtremaInicial: new DateTime(2026, 1, 1),
        FechaExtremaFinal: null, NumeroFolios: 0, NombreResponsable: "Responsable histórico",
        IdentificacionResponsable: "9001", IdUnidadConservacion: null,
        FechaRetencionGestion: null, FechaRetencionCentral: null, FechaRegistro: Version);

    private static ExpedienteCreateLookup Lookup() => new(
        "Tipo", 0, "Unidad", null, "Org", "Área", null, "Ciclo", "Serie", null,
        1, "ruta", "Autor", "Entidad");
}
