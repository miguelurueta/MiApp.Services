using System.Security.Claims;
using MiApp.Models.Models.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Account.Preferencias.Sidebar;
using Moq;
using Xunit;

namespace MiApp.Services.Tests;

public sealed class PropietarioSidebarServiceTests
{
    private readonly Mock<IIdentidadSidebarRepository> _datos = new(MockBehavior.Strict);
    private readonly Mock<IDbConnectionFactory> _fabrica = new(MockBehavior.Strict);
    private readonly PropietarioSidebarService _servicio;
    private readonly List<ModuloSidebar> _modulos = [
        new() { ModuloId=1, EmpresaId=2, TipoModulo="GESTOR DOCUMENTAL", Alias="gestion", EstadoEmpresa=1, EstadoModulo=1 },
        new() { ModuloId=2, EmpresaId=2, TipoModulo="WORKFLOW DOCUMENTAL", Alias="wf", EstadoEmpresa=1, EstadoModulo=1 },
        new() { ModuloId=3, EmpresaId=2, TipoModulo="WORKFLOW DOCUMENTAL", Alias="wfext", EstadoEmpresa=1, EstadoModulo=1 },
        new() { ModuloId=4, EmpresaId=2, TipoModulo="DOCUARCHI CONTENEDOR", Alias="da", EstadoEmpresa=1, EstadoModulo=1 },
        new() { ModuloId=5, EmpresaId=2, TipoModulo="RADICACION", Alias="ra", EstadoEmpresa=1, EstadoModulo=1 } ];

    public PropietarioSidebarServiceTests()
    {
        _fabrica.Setup(f => f.GetAvailableAliases()).Returns(["gestion", "wf", "wfext", "da", "ra"]);
        _datos.Setup(d => d.ConsultarModulosSidebarAsync(2, It.IsAny<CancellationToken>())).ReturnsAsync(_modulos);
        _datos.Setup(d => d.ConsultarIdentidadSidebarAsync(It.IsAny<OrigenUsuarioSidebar>(), It.IsAny<uint>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrigenUsuarioSidebar origen, uint usuario, string alias, CancellationToken _) =>
                new IdentidadSidebar { UsuarioGestionId = origen == OrigenUsuarioSidebar.Gestion ? usuario : 100, EmpresaId = origen == OrigenUsuarioSidebar.Gestion ? 2 : null, AccesoVigente = true });
        _servicio = new(_datos.Object, _fabrica.Object);
    }

    private static ClaimsPrincipal Principal(int modulo = 1, string alias = "gestion", uint usuario = 100) => new(new ClaimsIdentity([
        new("uid", usuario.ToString()), new("usuarioid", usuario.ToString()), new("emp", "2"), new("mod", modulo.ToString()), new("defaulalias", alias),
        new(ClaimTypes.NameIdentifier, usuario.ToString()), new(ClaimTypes.NameIdentifier, $"2:{modulo}:{usuario}") ], "fixture"));

    [Theory]
    [InlineData(1,"gestion",100u)]
    [InlineData(2,"wf",7u)]
    [InlineData(3,"wfext",7u)]
    [InlineData(4,"da",7u)]
    [InlineData(5,"ra",7u)]
    public async Task ModulosYWorkflowExtendidoCompartenSoloElPropietarioDirectoAcreditado(int modulo, string alias, uint uid)
    {
        var propietario = await _servicio.ResolverPropietarioSidebarAsync(Principal(modulo, alias, uid), default);
        Assert.Equal(100u, propietario!.UsuarioGestionId);
        Assert.Equal("gestion", propietario.AliasGestion);
        Assert.Equal(2, propietario.EmpresaId);
        _fabrica.Verify(f => f.GetOpenConnectionAsync(It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("uid", "100")]
    [InlineData("uid", "999")]
    [InlineData("emp", "2")]
    [InlineData("mod", "1")]
    [InlineData("defaulalias", "gestion")]
    [InlineData("usuarioid", "100")]
    [InlineData("pur", "RECOVERY")]
    [InlineData("pur", "OTRO")]
    [InlineData("sub", "2:9:100")]
    public async Task ClaimsDuplicadosOPropositoNoPermitidoSeRechazanAntesDeConsultar(string tipo, string valor)
    {
        var principal = Principal();
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(tipo, valor));
        Assert.Null(await _servicio.ResolverPropietarioSidebarAsync(principal, default));
        _datos.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("uid")]
    [InlineData("emp")]
    [InlineData("mod")]
    [InlineData("defaulalias")]
    public async Task ClaimObligatorioAusenteNoAdmiteFallback(string tipo)
    {
        var principal = Principal();
        var identidad = (ClaimsIdentity)principal.Identity!;
        identidad.RemoveClaim(identidad.FindFirst(tipo));
        Assert.Null(await _servicio.ResolverPropietarioSidebarAsync(principal, default));
        _datos.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(0u,true,2)]
    [InlineData(100u,false,2)]
    [InlineData(100u,true,99)]
    public async Task VinculoInexistenteInactivoOEmpresaAjenaNoAutoriza(uint propietarioId, bool vigente, int empresa)
    {
        _datos.Setup(d => d.ConsultarIdentidadSidebarAsync(It.IsAny<OrigenUsuarioSidebar>(), It.IsAny<uint>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IdentidadSidebar { UsuarioGestionId = propietarioId, EmpresaId = empresa, AccesoVigente = vigente });
        Assert.Null(await _servicio.ResolverPropietarioSidebarAsync(Principal(2,"wf",7), default));
    }

    [Fact]
    public async Task IdsNumericosIgualesDeModulosDistintosNoSeConfunden()
    {
        _datos.Setup(d => d.ConsultarIdentidadSidebarAsync(OrigenUsuarioSidebar.DocuArchi, 7, "da", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IdentidadSidebar { UsuarioGestionId = 101, AccesoVigente = true });
        Assert.Equal(100u, (await _servicio.ResolverPropietarioSidebarAsync(Principal(2,"wf",7), default))!.UsuarioGestionId);
        Assert.Equal(101u, (await _servicio.ResolverPropietarioSidebarAsync(Principal(4,"da",7), default))!.UsuarioGestionId);
    }

    [Fact]
    public async Task AliasAjenoYCatalogoInactivoSeRechazanSinLeerOrigen()
    {
        Assert.Null(await _servicio.ResolverPropietarioSidebarAsync(Principal(2,"da",7), default));
        _modulos[1].EstadoModulo = 0;
        Assert.Null(await _servicio.ResolverPropietarioSidebarAsync(Principal(2,"wf",7), default));
        _datos.Verify(d => d.ConsultarIdentidadSidebarAsync(It.IsAny<OrigenUsuarioSidebar>(), It.IsAny<uint>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task FalloTecnicoDeCatalogoConservaCausaEnLugarDeDenegar()
    {
        var causa = new TimeoutException("fixture");
        _datos.Setup(d => d.ConsultarModulosSidebarAsync(2, It.IsAny<CancellationToken>())).ThrowsAsync(causa);
        Assert.Same(causa, await Assert.ThrowsAsync<TimeoutException>(() => _servicio.ResolverPropietarioSidebarAsync(Principal(), default)));
    }
}
