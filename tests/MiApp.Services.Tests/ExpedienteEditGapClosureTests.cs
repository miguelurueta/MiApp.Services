using System.Reflection;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.GestorDocumental.Expedientes;
using MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace MiApp.Services.Tests;

public sealed class ExpedienteEditGapClosureTests
{
    private static readonly DateTime Version = new(2026, 10, 11, 12, 0, 0, DateTimeKind.Unspecified);

    [Fact]
    public void EditModelMapping_ExposesPersistedHistoricalResponsibleOnlyInEditProjection()
    {
        var mapper = typeof(ExpedienteEditModelService).GetMethod(
            "ToDto", BindingFlags.Static | BindingFlags.NonPublic);

        var dto = Assert.IsType<ExpedienteEditDetalleDto>(mapper!.Invoke(null, [Record()]));

        Assert.Null(dto.IdResponsable);
        Assert.Equal("Responsable histórico", dto.NombreResponsable);
        Assert.Equal("9001", dto.IdentificacionResponsable);
    }

    [Fact]
    public void ResponsibleInvalidDescriptor_IsSpecificAndStableHttp422()
    {
        var descriptor = EditarExpedienteErrorCatalog.Resolve("EXPEDIENTE_EDIT_RESPONSIBLE_INVALID");
        var response = EditarExpedienteErrorResponseFactory.Build<EditarExpedienteResponseDto>(
            descriptor.Code, "req-422");

        Assert.Equal(422, descriptor.HttpStatus);
        Assert.Equal("idResponsable", descriptor.Field);
        Assert.Equal(descriptor.Code, response.message);
        Assert.Equal("req-422", response.meta.RequestId);
        Assert.Equal(descriptor.Code, Assert.IsType<AppError>(Assert.Single(response.errors)).Code);
    }

    [Fact]
    public async Task InvalidPositiveResponsible_ReturnsSpecificErrorWithoutWrite()
    {
        var repository = BaseRepository();
        repository.Setup(x => x.ResolveResponsibleAsync(99, "DA", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExpedienteResponsibleLookup?)null);
        var useCase = BuildEditUseCase(repository.Object);

        var result = await useCase.ExecuteAsync(12, EditRequest(99), "127.0.0.1", "req-invalid");

        Assert.False(result.success);
        Assert.Equal("EXPEDIENTE_EDIT_RESPONSIBLE_INVALID", result.message);
        repository.Verify(x => x.UpdateAsync(It.IsAny<ExpedienteEditCommand>(), It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task NullResponsible_PreservesPersistedNameAndIdentification()
    {
        var repository = BaseRepository();
        ExpedienteEditCommand? captured = null;
        repository.Setup(x => x.UpdateAsync(It.IsAny<ExpedienteEditCommand>(), "DA",
                It.IsAny<CancellationToken>()))
            .Callback<ExpedienteEditCommand, string, CancellationToken>((command, _, _) => captured = command)
            .ReturnsAsync(new ExpedienteEditResult(12, "EXP-12", true));
        var useCase = BuildEditUseCase(repository.Object);

        var result = await useCase.ExecuteAsync(12, EditRequest(null), "127.0.0.1", "req-null");

        Assert.True(result.success);
        Assert.Equal("Responsable histórico", captured!.ResponsibleName);
        Assert.Equal("9001", captured.ResponsibleIdentification);
        repository.Verify(x => x.ResolveResponsibleAsync(It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PositiveResponsible_UsesBackendResolvedValues()
    {
        var repository = BaseRepository();
        repository.Setup(x => x.ResolveResponsibleAsync(88, "DA", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpedienteResponsibleLookup("Responsable nuevo", "8002"));
        ExpedienteEditCommand? captured = null;
        repository.Setup(x => x.UpdateAsync(It.IsAny<ExpedienteEditCommand>(), "DA",
                It.IsAny<CancellationToken>()))
            .Callback<ExpedienteEditCommand, string, CancellationToken>((command, _, _) => captured = command)
            .ReturnsAsync(new ExpedienteEditResult(12, "EXP-12", true));
        var useCase = BuildEditUseCase(repository.Object);

        var result = await useCase.ExecuteAsync(12, EditRequest(88), "127.0.0.1", "req-replace");

        Assert.True(result.success);
        Assert.Equal("Responsable nuevo", captured!.ResponsibleName);
        Assert.Equal("8002", captured.ResponsibleIdentification);
        Assert.Equal("EXP-12", captured.CodigoUnico);
    }

    [Theory]
    [InlineData(null, true, "EXPEDIENTE_CREATED")]
    [InlineData(88, true, "EXPEDIENTE_CREATED")]
    [InlineData(99, false, "EXPEDIENTE_REFERENCE_INVALID")]
    public async Task Creation_KeepsSharedLookupSemanticsAndNeverUsesEditValidator(
        int? idResponsable, bool lookupAvailable, string expectedCode)
    {
        var currentUser = CurrentUser();
        currentUser.Setup(x => x.HasPermission(DocuArchiPermissionsGD.GA_REGISTRA_EXPEDIENTES)).Returns(true);
        var scope = new Mock<IInstrumentoArchivisticoScopePolicy>();
        scope.Setup(x => x.ResolveAsync("DA"))
            .ReturnsAsync(new InstrumentoArchivisticoScope(true, null, "GLOBAL"));
        var retention = new Mock<IInstrumentoArchivisticoRetencionRepository>();
        retention.Setup(x => x.GetInstrumentAsync(1, "DA"))
            .ReturnsAsync(new InstrumentoRetencionInstrumentRow
                { IdInstrumento = 1, IdTipoInstrumento = 1, EstadoInstrumento = 1 });
        retention.Setup(x => x.GetSeriesRetentionAsync(1, 1, "DA"))
            .ReturnsAsync(new InstrumentoRetencionConfigurationRow
                { IdSerie = 1, TiempoRetencionGestion = 1, TiempoRetencionCentral = 1 });
        var repository = new Mock<IExpedienteWriteRepository>();
        repository.Setup(x => x.ResolveLookupAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(), idResponsable,
                It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<int>(), "DA", It.IsAny<CancellationToken>()))
            .ReturnsAsync(lookupAvailable ? Lookup() : null);
        repository.Setup(x => x.CreateAsync(It.IsAny<ExpedienteWriteCommand>(), "DA",
                It.IsAny<Func<ExpedienteWriteResult, CancellationToken, Task<string>>>(),
                It.IsAny<Func<string, CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpedienteWriteResult(12, 1, "26-1-7-1", "EXP-12", 1, "ruta"));
        var useCase = new CrearExpedienteUseCase(currentUser.Object, scope.Object, retention.Object,
            repository.Object, Mock.Of<IExpedienteIndiceXmlInitializer>(),
            Mock.Of<ILogger<CrearExpedienteUseCase>>());

        var result = await useCase.ExecuteAsync(CreateRequest(idResponsable), "127.0.0.1", "req-create");

        Assert.Equal(lookupAvailable, result.success);
        Assert.Equal(expectedCode, result.message);
        repository.Verify(x => x.ResolveResponsibleAsync(It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TechnicalFailure_LogsRequiredFieldsWithoutRawExceptionMessage()
    {
        const string secret = "Server=secret;Password=do-not-log";
        var repository = BaseRepository();
        repository.Setup(x => x.GetForEditAsync(12, "DA", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException(secret));
        var logger = new CaptureLogger<EditarExpedienteUseCase>();
        var useCase = BuildEditUseCase(repository.Object, logger);

        var result = await useCase.ExecuteAsync(12, EditRequest(null), "127.0.0.1", "req-log");

        Assert.Equal("EXPEDIENTE_EDIT_FAILED", result.message);
        var entry = Assert.Single(logger.Entries);
        Assert.DoesNotContain(secret, entry.Rendered, StringComparison.Ordinal);
        Assert.Null(entry.Exception);
        Assert.Contains("RequestId", entry.Fields.Keys);
        Assert.Contains("UsuarioId", entry.Fields.Keys);
        Assert.Contains("Stage", entry.Fields.Keys);
        Assert.Contains("DurationMs", entry.Fields.Keys);
        Assert.Contains("ErrorCode", entry.Fields.Keys);
        Assert.Contains("MetaStatus", entry.Fields.Keys);
        Assert.Contains("HttpStatus", entry.Fields.Keys);
    }

    private static Mock<IExpedienteWriteRepository> BaseRepository()
    {
        var repository = new Mock<IExpedienteWriteRepository>();
        repository.Setup(x => x.GetForEditAsync(12, "DA", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Record());
        repository.Setup(x => x.ResolveLookupAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(), null,
                It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<int>(), "DA", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Lookup());
        return repository;
    }

    private static EditarExpedienteUseCase BuildEditUseCase(
        IExpedienteWriteRepository repository, ILogger<EditarExpedienteUseCase>? logger = null)
    {
        var permission = new Mock<IExpedientePermissionPolicy>();
        permission.Setup(x => x.CanEdit()).Returns(true);
        permission.Setup(x => x.CanManage()).Returns(false);
        var scope = new Mock<IInstrumentoArchivisticoScopePolicy>();
        scope.Setup(x => x.ResolveAsync("DA"))
            .ReturnsAsync(new InstrumentoArchivisticoScope(true, null, "GLOBAL"));
        var retention = new Mock<IExpedienteRetencionService>();
        retention.Setup(x => x.CalculateAsync(It.IsAny<EditarExpedienteRequestDto>(), "DA"))
            .ReturnsAsync(((DateTime?)null, (DateTime?)null, (string?)null));

        return new EditarExpedienteUseCase(CurrentUser().Object, scope.Object, repository,
            new ExpedienteUpdateValidator(), permission.Object, new ExpedienteEstadoPolicy(),
            new ExpedienteOwnershipPolicy(), new ExpedienteAutoRegistroPolicy(), retention.Object,
            logger ?? Mock.Of<ILogger<EditarExpedienteUseCase>>());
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

    private static EditarExpedienteRequestDto EditRequest(int? idResponsable) => new()
    {
        NombreExpediente = "Expediente",
        IdTipoExpediente = 1,
        IdTipoUnidadDocumental = 1,
        IdInstrumento = 1,
        IdCiclo = 1,
        IdOrganigrama = 5,
        IdArea = 46,
        IdSerie = 2,
        FechaExtremaInicial = new DateTime(2026, 1, 1),
        IdResponsable = idResponsable,
        RowVersion = ExpedienteRowVersionCodec.Encode(Version)
    };

    private static CrearExpedienteRequestDto CreateRequest(int? idResponsable) => new()
    {
        NombreExpediente = "Expediente",
        IdTipoExpediente = 1,
        IdTipoUnidadDocumental = 1,
        IdInstrumento = 1,
        IdCiclo = 1,
        IdOrganigrama = 5,
        IdArea = 46,
        IdSerie = 1,
        FechaExtremaInicial = new DateTime(2026, 1, 1),
        IdResponsable = idResponsable
    };

    private static ExpedienteEditRecord Record() => new(12, "EXP-12", "Expediente", null,
        1, 0, 7, null, 1, 1, 1, 1, null, 5, 46, 2, null,
        new DateTime(2026, 1, 1), null, 0, "Responsable histórico", "9001", null,
        null, null, null, Version);

    private static ExpedienteCreateLookup Lookup() => new(
        "Tipo", 0, "Unidad", null, "Org", "Área", null, "Ciclo", "Serie", null,
        null, null, 1, "ruta", "Autor", "Entidad");

    private sealed class CaptureLogger<T> : ILogger<T>
    {
        public List<LogEntry> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var fields = state is IEnumerable<KeyValuePair<string, object?>> values
                ? values.Where(pair => pair.Key != "{OriginalFormat}")
                    .ToDictionary(pair => pair.Key, pair => pair.Value)
                : new Dictionary<string, object?>();
            Entries.Add(new LogEntry(formatter(state, exception), exception, fields));
        }
    }

    private sealed record LogEntry(
        string Rendered, Exception? Exception, IReadOnlyDictionary<string, object?> Fields);
}
