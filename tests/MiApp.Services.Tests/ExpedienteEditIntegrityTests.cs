using System.Data;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Services.Service.GestorDocumental.Expedientes;
using Moq;
using Xunit;

namespace MiApp.Services.Tests;

public sealed class ExpedienteEditIntegrityTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(2, false)]
    public void EstadoPolicy_SoloEstadoUnoEsEditable(int state, bool expected) =>
        Assert.Equal(expected, new ExpedienteEstadoPolicy().IsEditable(Record(state)));

    [Theory]
    [InlineData(null, false)]
    [InlineData(0, false)]
    [InlineData(9, true)]
    public void AutoRegistroPolicy_BloqueaOrigenAutomatico(int? id, bool blocked) =>
        Assert.Equal(blocked, new ExpedienteAutoRegistroPolicy().IsBlocked(Record(1) with { IdAutoRegistro = id }));

    [Fact]
    public void RowVersion_EsOpacoReversibleYEstricto()
    {
        var source = new DateTime(2026, 10, 11, 12, 34, 56, DateTimeKind.Unspecified);
        var token = ExpedienteRowVersionCodec.Encode(source);
        Assert.True(ExpedienteRowVersionCodec.TryDecode(token, out var decoded));
        Assert.Equal(source.Ticks, decoded.Ticks);
        Assert.False(ExpedienteRowVersionCodec.TryDecode("638958404967890000", out _));
    }

    [Fact]
    public void Validator_DistingueVersionAusenteEInvalida()
    {
        var validator = new ExpedienteUpdateValidator();
        Assert.Equal("EXPEDIENTE_EDIT_ROW_VERSION_REQUIRED", validator.Validate(Request(""))?.Code);
        Assert.Equal("EXPEDIENTE_EDIT_ROW_VERSION_INVALID", validator.Validate(Request("invalid"))?.Code);
        Assert.Null(validator.Validate(Request(ExpedienteRowVersionCodec.Encode(DateTime.UtcNow))));
    }

    [Fact]
    public async Task Repository_ConflictoAtomico_NoEscribeLog()
    {
        var version = new DateTime(2026, 10, 11, 12, 0, 0, DateTimeKind.Unspecified);
        var transactional = new ConflictEngine();
        var connection = new FakeConnection();
        var repository = new ExpedienteWriteRepository(Mock.Of<IDapperCrudEngine>(), transactional,
            new FakeConnectionFactory(connection));

        var result = await repository.UpdateAsync(Command(version), "DA", CancellationToken.None);

        Assert.False(result.Updated);
        Assert.Equal(version, transactional.Update!.Filters["fecha_registro"]);
        Assert.Equal(12, transactional.Update.Filters["ID_EXPEDIENTE"]);
        Assert.False(transactional.LogWritten);
        Assert.True(connection.Transaction.RolledBack);
    }

    private static EditarExpedienteRequestDto Request(string token) => new()
    {
        NombreExpediente = "Expediente", IdTipoExpediente = 1, IdTipoUnidadDocumental = 1,
        IdInstrumento = 1, IdCiclo = 1, IdOrganigrama = 1, IdArea = 1, IdSerie = 1,
        FechaExtremaInicial = new DateTime(2026, 1, 1), RowVersion = token
    };

    private static ExpedienteEditRecord Record(int state) => new(
        IdExpediente: 12, CodigoUnico: "EXP-12", NombreExpediente: "Expediente",
        AliasExpediente: null, EstadoExpediente: state, EstadoPublico: 0, IdUsuarioGestion: 7,
        IdAutoRegistro: null, IdTipoExpediente: 1, IdTipoUnidadDocumental: 1,
        IdInstrumento: 1, IdCiclo: 1, IdFondo: null, IdOrganigrama: 5, IdArea: 46,
        IdSerie: 2, IdSubSerie: null, FechaExtremaInicial: new DateTime(2026, 1, 1),
        FechaExtremaFinal: null, NumeroFolios: 0, NombreResponsable: "Histórico",
        IdentificacionResponsable: "9001", IdUnidadConservacion: null,
        FechaRetencionGestion: null, FechaRetencionCentral: null,
        FechaRegistro: new DateTime(2026, 10, 11, 12, 0, 0));

    private static ExpedienteEditCommand Command(DateTime version) => new(12, 7, 1, "user", "127.0.0.1",
        "Expediente", null, 1, 1, 1, 1, null, 5, 46, 2, null,
        new DateTime(2026, 1, 1), null, 0, null, null, null, version,
        "Histórico", "9001", new ExpedienteCreateLookup("Tipo", 0, "Unidad", null, "Org", "Área",
            null, "Ciclo", "Serie", null, 1, "ruta", "Autor", "Entidad"),
        CodigoUnico: "EXP-12");

    private sealed class ConflictEngine : IDapperCrudTransactionalEngine
    {
        public QueryOptions? Update { get; private set; }
        public bool LogWritten { get; private set; }
        public Task<QueryResult<bool>> UpdateExactBeginTransV2Async(QueryOptions option, IDbConnection connection,
            IDbTransaction transaction, CancellationToken cancellationToken)
        {
            Update = option;
            return Task.FromResult(new QueryResult<bool> { Success = true, Data = [false] });
        }
        public Task<QueryResult<int>> InsertExactBeginTransV2Async(QueryOptions option, IDbConnection connection,
            IDbTransaction transaction, CancellationToken cancellationToken)
        {
            LogWritten = true;
            return Task.FromResult(new QueryResult<int> { Success = true, Data = [1] });
        }
        public Task<QueryResult<long>> InsertLongBeginTransV2Async(QueryOptions o, IDbConnection c,
            IDbTransaction t, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeConnectionFactory(FakeConnection connection) : IDbConnectionFactory
    {
        public IDbConnection GetOpenConnection(string? dbAlias = null) => connection;
        public Task<IDbConnection> GetOpenConnectionAsync(string? dbAlias = null) => Task.FromResult<IDbConnection>(connection);
        public string ProviderBsd() => "MYSQL";
        public IEnumerable<string> GetAvailableAliases() => ["DA"];
    }

    private sealed class FakeConnection : IDbConnection
    {
        public FakeTransaction Transaction { get; } = new();
        public string ConnectionString { get; set; } = string.Empty;
        public int ConnectionTimeout => 0;
        public string Database => "test";
        public ConnectionState State => ConnectionState.Open;
        public IDbTransaction BeginTransaction() => Transaction;
        public IDbTransaction BeginTransaction(IsolationLevel il) { Transaction.Isolation = il; return Transaction; }
        public void ChangeDatabase(string databaseName) { }
        public void Close() { }
        public IDbCommand CreateCommand() => throw new NotSupportedException();
        public void Open() { }
        public void Dispose() { }
    }

    private sealed class FakeTransaction : IDbTransaction
    {
        public bool RolledBack { get; private set; }
        public IDbConnection? Connection => null;
        public IsolationLevel IsolationLevel => Isolation;
        public IsolationLevel Isolation { get; set; }
        public void Commit() { }
        public void Rollback() => RolledBack = true;
        public void Dispose() { }
    }
}
