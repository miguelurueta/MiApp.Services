using System.Security.Claims;
using AutoMapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiApp.DTOs.DTOs.Account.Preferencias.Sidebar;
using MiApp.Models.Models.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Account.Preferencias.Sidebar;
using MiApp.Services.Service.Mapping.Account;
using Moq;
using Xunit;

namespace MiApp.Services.Tests;

public sealed class PreferenciaSidebarServiceTests
{
    public static IEnumerable<object[]> ParesPermitidos() =>
        from color in new[] { "blue", "violet", "lightBlue", "sky", "white", "gray" }
        from patron in new[] { "none", "school", "technology", "documents", "geometry", "nature" }
        select new object[] { color, patron };

    private readonly Mock<IPropietarioSidebarService> _propietarios = new(MockBehavior.Strict);
    private readonly Mock<IPreferenciaSidebarRepository> _repositorio = new(MockBehavior.Strict);
    private readonly CapturaLogs _logs = new();
    private readonly PreferenciaSidebarService _servicio;
    private static readonly ClaimsPrincipal Principal = new(new ClaimsIdentity([new Claim("uid", "7")], "fixture"));

    public PreferenciaSidebarServiceTests()
    {
        _propietarios.Setup(p => p.ResolverPropietarioSidebarAsync(Principal, It.IsAny<CancellationToken>())).ReturnsAsync(
            new PropietarioSidebar { UsuarioGestionId = 100, EmpresaId = 2, AliasGestion = "gestion" });
        var perfil = new PerfilSidebarPrueba();
        var mapper = new MapperConfiguration(c => c.AddProfile(perfil), NullLoggerFactory.Instance).CreateMapper();
        _servicio = new PreferenciaSidebarService(_propietarios.Object, _repositorio.Object, mapper, new(_logs));
    }

    [Theory]
    [MemberData(nameof(ParesPermitidos))]
    public async Task AceptaLos36ParesSinNormalizarYMapeaUtc(string color, string patron)
    {
        _repositorio.Setup(r => r.GuardarPreferenciaSidebarAsync(100, 2, "gestion", color, patron, 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoGuardadoSidebar { Estado = EstadoGuardadoSidebar.Guardado,
                Preferencia = new() { UsuarioGestionId = 100, SidebarColor = color, SidebarPattern = patron, Revision = 1,
                    UpdatedAt = new DateTime(2026, 12, 13, 1, 2, 3, DateTimeKind.Unspecified) } });
        var respuesta = await _servicio.GuardarPreferenciaSidebarAsync(Principal,
            new() { SidebarColor = color, SidebarPattern = patron, ExpectedRevision = 0 }, "req-36", default);
        Assert.True(respuesta.success);
        Assert.Equal("OK", respuesta.message);
        Assert.Equal(color, respuesta.data!.SidebarColor);
        Assert.Equal(patron, respuesta.data.SidebarPattern);
        Assert.Equal(DateTimeKind.Utc, respuesta.data.UpdatedAt!.Value.Kind);
        Assert.Equal(1, respuesta.data.Revision);
        Assert.Equal("req-36", respuesta.meta!.RequestId);
    }

    [Theory]
    [InlineData("Blue", "none", 0)]
    [InlineData(" blue", "none", 0)]
    [InlineData("blue ", "none", 0)]
    [InlineData("url(red)", "none", 0)]
    [InlineData("blue", "None", 0)]
    [InlineData("blue", "https://fixture.invalid", 0)]
    [InlineData("blue", "none", -1)]
    public async Task CatalogoInvalidoNoConsultaIdentidadNiPersistencia(string color, string patron, int revision)
    {
        var respuesta = await _servicio.GuardarPreferenciaSidebarAsync(Principal,
            new() { SidebarColor = color, SidebarPattern = patron, ExpectedRevision = revision }, "req-invalid", default);
        Assert.Equal(400, PreferenciaSidebarErrorResponseFactory.ObtenerEstadoHttpSidebar(respuesta));
        _propietarios.Verify(p => p.ResolverPropietarioSidebarAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()), Times.Never);
        _repositorio.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DefaultsSoloPorAusenciaYFalloNoSeConvierteEnLecturaExitosa()
    {
        _repositorio.Setup(r => r.ConsultarPreferenciaSidebarAsync(100, "gestion", It.IsAny<CancellationToken>())).ReturnsAsync((PreferenciaSidebar?)null);
        var ausente = await _servicio.ConsultarPreferenciaSidebarAsync(Principal, "req-defaults", default);
        Assert.True(ausente.success);
        Assert.Equal("blue", ausente.data!.SidebarColor);
        Assert.Equal("none", ausente.data.SidebarPattern);
        Assert.Equal(0, ausente.data.Revision);
        Assert.Null(ausente.data.UpdatedAt);
        _repositorio.Setup(r => r.ConsultarPreferenciaSidebarAsync(100, "gestion", It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException("contenido privado"));
        var fallida = await _servicio.ConsultarPreferenciaSidebarAsync(Principal, "req-error", default);
        Assert.False(fallida.success);
        Assert.Null(fallida.data);
        Assert.Equal(503, PreferenciaSidebarErrorResponseFactory.ObtenerEstadoHttpSidebar(fallida));
    }

    [Theory]
    [InlineData(EstadoGuardadoSidebar.RevisionEnConflicto, 409)]
    [InlineData(EstadoGuardadoSidebar.LimiteDeRevision, 409)]
    [InlineData(EstadoGuardadoSidebar.PropietarioNoVigente, 403)]
    public async Task TraduceRechazosSinReintentar(EstadoGuardadoSidebar estado, int status)
    {
        _repositorio.Setup(r => r.GuardarPreferenciaSidebarAsync(100, 2, "gestion", "blue", "none", int.MaxValue, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoGuardadoSidebar { Estado = estado });
        var respuesta = await _servicio.GuardarPreferenciaSidebarAsync(Principal,
            new() { SidebarColor = "blue", SidebarPattern = "none", ExpectedRevision = int.MaxValue }, "req-conflict", default);
        Assert.Equal(status, PreferenciaSidebarErrorResponseFactory.ObtenerEstadoHttpSidebar(respuesta));
        if (estado == EstadoGuardadoSidebar.LimiteDeRevision)
            Assert.Contains("máximo", System.Text.Json.JsonSerializer.Serialize(respuesta, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        _repositorio.Verify(r => r.GuardarPreferenciaSidebarAsync(100, 2, "gestion", "blue", "none", int.MaxValue, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ErrorSinExcepcionYRollbackSecundarioMantienenCausaClasificacionYCorrelacionSeguras()
    {
        var secreto = new string('X', 700) + " password=fixture-privado; SELECT token FROM fixture; C:\\privado\\dato; persona@fixture.invalid";
        var principal = new FalloResultadoSidebarException(777, 0, new TimeoutException(secreto));
        var diagnostico = new DatabaseOperationDiagnostics();
        diagnostico.Capture("ActualizarPreferenciaSidebar", principal);
        diagnostico.CaptureSecondary("RevertirPreferenciaSidebar", new Exception(secreto));
        var causa = new DatabaseOperationDiagnosticException(diagnostico);
        var respuesta = new PreferenciaSidebarErrorResponseFactory(_logs).CrearRespuestaErrorSidebar(null, "req-correlated", OperacionSidebar.GuardarPreferencia, 8, causa, 100);
        Assert.Same(principal, causa.InnerException);
        Assert.Same(principal.InnerException, causa.InnerException!.InnerException);
        Assert.Equal(503, PreferenciaSidebarErrorResponseFactory.ObtenerEstadoHttpSidebar(respuesta));
        Assert.Equal("DEPENDENCY_TIMEOUT", respuesta.meta!.Metadata!["TechnicalCode"]);
        Assert.Equal(777, respuesta.meta.Metadata["EngineErrorCode"]);
        Assert.Equal(true, respuesta.meta.Metadata["RollbackFailed"]);
        var publico = System.Text.Json.JsonSerializer.Serialize(respuesta) + string.Join(" ", _logs.Eventos);
        foreach (var privado in new[] { "fixture-privado", "SELECT", "C:\\privado", "persona@fixture", new string('X', 30) }) Assert.DoesNotContain(privado, publico);
        Assert.Contains("req-correlated", _logs.Eventos.Single());
        Assert.Contains("ActualizarPreferenciaSidebar", _logs.Eventos.Single());
        Assert.Contains("usuarioId=100", _logs.Eventos.Single());
        Assert.Equal("req-correlated", respuesta.meta.RequestId);
    }

    [Fact]
    public void CausaDesconocidaNoInventaCodigoTecnicoYResultadoSinCausaConservaCodigoDelMotor()
    {
        var fabrica = new PreferenciaSidebarErrorResponseFactory(_logs);
        var desconocida = fabrica.CrearRespuestaErrorSidebar(null, "req-unknown", OperacionSidebar.ConsultarPreferencia, 1, new Exception("privado"));
        Assert.Equal(500, PreferenciaSidebarErrorResponseFactory.ObtenerEstadoHttpSidebar(desconocida));
        Assert.False(desconocida.meta!.Metadata!.ContainsKey("TechnicalCode"));
        var resultado = fabrica.CrearRespuestaErrorSidebar(null, "req-result", OperacionSidebar.ConsultarPreferencia, 1,
            new FalloResultadoSidebarException(928, null, null));
        Assert.Equal(928, resultado.meta!.Metadata!["EngineErrorCode"]);
        Assert.Equal("DATABASE_RESULT_NOT_ACCREDITED", resultado.meta.Metadata["TechnicalCode"]);
    }

    [Fact]
    public async Task GuardadoExitosoSinFilaNoProduceDefaults()
    {
        _repositorio.Setup(r => r.GuardarPreferenciaSidebarAsync(100, 2, "gestion", "blue", "none", 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoGuardadoSidebar { Estado = EstadoGuardadoSidebar.Guardado });
        var respuesta = await _servicio.GuardarPreferenciaSidebarAsync(Principal,
            new() { SidebarColor = "blue", SidebarPattern = "none", ExpectedRevision = 0 }, "req-no-row", default);
        Assert.False(respuesta.success);
        Assert.Null(respuesta.data);
        Assert.Equal(500, PreferenciaSidebarErrorResponseFactory.ObtenerEstadoHttpSidebar(respuesta));
    }

    private sealed class PerfilSidebarPrueba : Profile { public PerfilSidebarPrueba() => PreferenciaSidebarMapping.RegistrarMapeoPreferenciaSidebar(this); }

    public sealed class CapturaLogs : ILogger<PreferenciaSidebarErrorResponseFactory>
    {
        public List<string> Eventos { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Assert.Null(exception);
            Eventos.Add(formatter(state, exception));
        }
    }
}
