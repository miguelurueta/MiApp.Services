using System.Diagnostics;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Acciones;

public sealed partial class ConsultaPreviaRadicadoActionService
{
    /// <summary>Prepara campos y referencias compatibles sin persistir datos, separando fallos técnicos de referencias no disponibles.</summary>
    /// <param name="request">Solicitud pública existente de origen, destino y modo de copia.</param>
    /// <param name="alias">Alias autenticado para todas las lecturas.</param>
    /// <param name="usuarioId">Actor positivo del contexto autenticado.</param>
    /// <param name="requestId">Correlación recibida que se normaliza antes de usarla.</param>
    /// <param name="cancellationToken">Cancelación propagada durante las lecturas.</param>
    /// <returns>Preview compatible o fallo seguro del catálogo vigente.</returns>
    private async Task<AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>> PrepararCopiaDatosRadicadoAsync(
        ConsultaPreviaRadicadoCopiarDatosRequestDto request, string alias, long usuarioId, string requestId, CancellationToken cancellationToken)
    {
        var correlacion = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
        var inicio = Stopwatch.StartNew();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = BuildCommand(request);
            var validation = ValidateCopiarDatosRequest(command, alias, usuarioId, correlacion);
            if (validation is not null)
                return _errorFactory.CompletarDiagnosticoCopiaConsultaPrevia(validation, correlacion, _logger, usuarioId, inicio.ElapsedMilliseconds);
            var origen = await LoadOrigenDetalle(command, alias, usuarioId, correlacion, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!origen.success)
                return CrearFalloDependenciaCopia(origen, correlacion, ConsultaPreviaRadicadoErrorCatalog.CopiarRadicadoOrigenNotFound, usuarioId, inicio.ElapsedMilliseconds);
            var destino = await LoadPlantillaDestino(command, alias, usuarioId, correlacion, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!destino.success)
                return CrearFalloDependenciaCopia(destino, correlacion, ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaDestinoInvalida, usuarioId, inicio.ElapsedMilliseconds);
            var mapping = BuildCampoMapping(origen.data, destino.data, command);
            if (mapping.Campos.Count == 0)
                return _errorFactory.CrearFalloCopiaConsultaPrevia<ConsultaPreviaRadicadoCopiarDatosResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.CopiarSinCamposCompatibles, "campos", correlacion,
                    logger: _logger, usuarioId: usuarioId, duracionMs: inicio.ElapsedMilliseconds);
            await EnriquecerReferenciasCopiaAsync(mapping.Campos, origen.data, command, alias, correlacion, cancellationToken);
            mapping.RequiereConfirmacionSobrescritura = mapping.Campos.Any(c => c.Estrategia == "copiar" && c.SobrescribeValorExistente);
            cancellationToken.ThrowIfCancellationRequested();
            return _errorFactory.CompletarDiagnosticoCopiaConsultaPrevia(
                Success(BuildCopiarDatosResponse(command, mapping, correlacion), correlacion), correlacion, _logger, usuarioId, inicio.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception causa)
        {
            return _errorFactory.CrearFalloCopiaConsultaPrevia<ConsultaPreviaRadicadoCopiarDatosResponseDto>(
                causa is DatabaseOperationDiagnosticException or InvalidOperationException
                    ? ConsultaPreviaRadicadoErrorCatalog.CopiarRepositoryError : ConsultaPreviaRadicadoErrorCatalog.CopiarUnexpected,
                causa is DatabaseOperationDiagnosticException or InvalidOperationException ? "repository" : "unexpected",
                correlacion, causa, logger: _logger, usuarioId: usuarioId, duracionMs: inicio.ElapsedMilliseconds);
        }
    }

    /// <summary>Adjunta IDs acreditados por rol y conserva como sugerencia los campos especiales sin referencia válida.</summary>
    /// <param name="campos">Campos visibles compatibles ya preparados para el destino.</param>
    /// <param name="origen">Detalle leído previamente, cuya identidad y valores deben seguir coincidiendo.</param>
    /// <param name="command">Origen y tipo normalizados de la solicitud existente.</param>
    /// <param name="alias">Alias autenticado compartido por documento y catálogos.</param>
    /// <param name="requestId">Correlación segura del recorrido.</param>
    /// <param name="cancellationToken">Cancelación entre lecturas de documento y catálogos.</param>
    /// <returns>Tarea completada tras preparar referencias; los fallos técnicos no producen éxito parcial.</returns>
    private async Task EnriquecerReferenciasCopiaAsync(IReadOnlyList<ConsultaPreviaRadicadoCampoCopiableModel> campos,
        ConsultaPreviaRadicadoDetalleDto origen, ConsultaPreviaRadicadoCopiarDatosCommand command,
        string alias, string requestId, CancellationToken cancellationToken)
    {
        var especiales = campos.Where(c => c.NombreCanonico.Equals("remitente", StringComparison.OrdinalIgnoreCase)
            || c.NombreCanonico.Equals("destinatario", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (especiales.Length == 0) return;
        foreach (var campo in especiales)
        {
            campo.Referencia = null;
            campo.Estrategia = "sugerir";
        }
        if (_actionRepository is null) return;
        var referencias = await _actionRepository.GetReferenciasEspecialesOrigenAsync(command.RadicadoOrigen,
            command.IdPlantillaOrigen, command.TipoDestino, alias, requestId, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        ValidarCoherenciaOrigenCopia(referencias, origen, especiales, command, alias);
        if (!referencias!.MapeoAcreditado) return;

        var remitentes = especiales.Where(c => c.NombreCanonico.Equals("remitente", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (remitentes.Length > 0 && referencias.IdTerceroExterno is > 0 and <= int.MaxValue)
        {
            var existe = await _actionRepository.TerceroExternoExistsAsync(referencias.IdTerceroExterno.Value, alias, requestId, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (existe && CoincideTextoReferenciaCopia(referencias.RemitenteTexto, referencias.NombreTerceroExterno))
                foreach (var campo in remitentes)
                {
                    campo.Referencia = new ConsultaPreviaRadicadoCampoReferenciaModel
                    {
                        Rol = "remitente", Tipo = "tercero_externo", Id = referencias.IdTerceroExterno.Value,
                        NombreCampoIdDestino = "Destinatario_Externo_id_Dest_Ext"
                    };
                    campo.Estrategia = "copiar";
                }
        }
        var destinatarios = especiales.Where(c => c.NombreCanonico.Equals("destinatario", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (destinatarios.Length > 0 && referencias.IdRemitenteInterno is > 0 and <= int.MaxValue && _remitDestInternoRepository is not null)
        {
            var diagnostico = new DatabaseOperationDiagnostics();
            cancellationToken.ThrowIfCancellationRequested();
            var interno = await _remitDestInternoRepository.SolicitaEstructuraIdUsuarioGestion((int)referencias.IdRemitenteInterno.Value, alias, diagnostico);
            cancellationToken.ThrowIfCancellationRequested();
            if (interno is null) diagnostico.Capture("consulta-previa-copia-interno", null);
            diagnostico.ThrowIfFailed();
            if (interno!.success && interno.data?.Estado_Usuario == 1
                && CoincideTextoReferenciaCopia(referencias.DestinatarioTexto, interno.data.Nombre_Remitente))
                foreach (var campo in destinatarios)
                {
                    campo.Referencia = new ConsultaPreviaRadicadoCampoReferenciaModel
                    {
                        Rol = "destinatario", Tipo = "remitente_interno", Id = referencias.IdRemitenteInterno.Value,
                        NombreCampoIdDestino = "Remit_Dest_Interno_id_Remit_Dest_Int"
                    };
                    campo.Estrategia = "copiar";
                }
        }
    }

    /// <summary>Contrasta texto documental con el catálogo obtenido por ID; un desacuerdo conserva sugerencia y nunca busca otra persona por nombre.</summary>
    /// <param name="textoDocumental">Nombre histórico de la fila acreditada.</param>
    /// <param name="textoCatalogo">Nombre del catálogo consultado por el ID del dominio correcto.</param>
    /// <returns>Verdadero sólo si ambos textos no vacíos coinciden tras recortar extremos e ignorar mayúsculas.</returns>
    private static bool CoincideTextoReferenciaCopia(string? textoDocumental, string? textoCatalogo)
        => !string.IsNullOrWhiteSpace(textoDocumental) && !string.IsNullOrWhiteSpace(textoCatalogo)
            && string.Equals(textoDocumental.Trim(), textoCatalogo.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Rechaza mezclar identidades o valores documentales observados en estados distintos, sin buscar personas por nombre.</summary>
    /// <param name="referencias">Contexto interno de la proyección de referencias.</param>
    /// <param name="origen">Detalle que suministró el texto del preview.</param>
    /// <param name="especiales">Campos especiales cuyo texto se contrasta con la misma fila documental.</param>
    /// <param name="command">Identidad pública de origen y dirección compatible.</param>
    /// <param name="alias">Alias autenticado requerido en la proyección.</param>
    private static void ValidarCoherenciaOrigenCopia(ConsultaPreviaRadicadoReferenciasEspecialesOrigenModel? referencias,
        ConsultaPreviaRadicadoDetalleDto origen, IReadOnlyList<ConsultaPreviaRadicadoCampoCopiableModel> especiales,
        ConsultaPreviaRadicadoCopiarDatosCommand command, string alias)
    {
        var identidad = referencias?.IdentidadDocumental;
        var direccion = command.TipoDestino == "entrante" ? DireccionPlantillaRadicacion.Entrante : DireccionPlantillaRadicacion.Saliente;
        var coherente = identidad is not null && referencias!.IdRadicado > 0
            && origen.IdRadicado == referencias.IdRadicado && identidad.IdDocumento == referencias.IdRadicado
            && identidad.IdPlantilla == referencias.IdPlantilla && referencias.IdPlantilla == command.IdPlantillaOrigen
            && origen.IdPlantilla == command.IdPlantillaOrigen && identidad.Direccion == direccion
            && string.Equals(referencias.AliasDa, alias, StringComparison.OrdinalIgnoreCase)
            && string.Equals(identidad.Consecutivo, command.RadicadoOrigen, StringComparison.Ordinal)
            && string.Equals(referencias.Radicado, command.RadicadoOrigen, StringComparison.Ordinal)
            && string.Equals(origen.Radicado, command.RadicadoOrigen, StringComparison.Ordinal)
            && string.Equals(origen.Tipo, command.TipoDestino, StringComparison.OrdinalIgnoreCase)
            && especiales.All(c => string.Equals(NormalizeComparable(c.Valor), NormalizeComparable(
                c.NombreCanonico.Equals("remitente", StringComparison.OrdinalIgnoreCase) ? referencias.RemitenteTexto : referencias.DestinatarioTexto), StringComparison.Ordinal));
        if (!coherente)
        {
            var diagnostico = new DatabaseOperationDiagnostics();
            diagnostico.Capture("consulta-previa-documental-IdentidadInconsistente", null);
            throw new DatabaseOperationDiagnosticException(diagnostico);
        }
    }
}
