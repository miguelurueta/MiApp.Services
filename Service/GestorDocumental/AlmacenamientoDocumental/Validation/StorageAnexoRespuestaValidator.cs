using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public interface IStorageAnexoRespuestaValidator
    {
        IReadOnlyList<StorageError> ValidatePayload(
            StorageAnexoRespuestaInputModel? anexoRespuesta,
            long idAlmacen,
            string? nombreGabinete,
            string? nombreArchivo);

        /// <summary>Valida existencia e identificador del padre y sus restricciones de estado sin impedir anexos durante preparación.</summary>
        /// <param name="parent">Padre leído y bloqueado en la transacción; null indica que no existe.</param>
        /// <returns>Error compatible si falta el padre, su identificador no es positivo o alguno de sus estados es negativo; null cuando admite el anexo.</returns>
        StorageError? ValidateParent(StorageAnexoRespuestaParentValidationRow? parent);

        IReadOnlyList<StorageError> ValidateSourceOfTruth(IReadOnlyList<StorageAnexoRespuestaSchemaColumnRow>? columns);
    }

    public sealed class StorageAnexoRespuestaValidator : IStorageAnexoRespuestaValidator
    {
        private const int MaxNombreGabineteLength = 10;
        private const int MaxNombreArchivoLength = 120;

        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars()
            .Concat(new[] { '/', '\\' })
            .Distinct()
            .ToArray();

        private readonly IStorageAnexoRespuestaErrorFactory _errorFactory;

        public StorageAnexoRespuestaValidator(IStorageAnexoRespuestaErrorFactory errorFactory)
        {
            _errorFactory = errorFactory;
        }

        public IReadOnlyList<StorageError> ValidatePayload(
            StorageAnexoRespuestaInputModel? anexoRespuesta,
            long idAlmacen,
            string? nombreGabinete,
            string? nombreArchivo)
        {
            if (anexoRespuesta == null)
            {
                return Array.Empty<StorageError>();
            }

            var errors = new List<StorageError>();

            if (anexoRespuesta.IdRespuestaRadicado <= 0)
            {
                AddInvalid(errors, "IdRespuestaRadicado debe ser mayor que cero");
            }

            if (idAlmacen <= 0)
            {
                AddInvalid(errors, "idAlmacen debe ser mayor que cero");
            }

            ValidateRequiredText(errors, nombreGabinete, nameof(nombreGabinete), MaxNombreGabineteLength);
            ValidateRequiredText(errors, nombreArchivo, nameof(nombreArchivo));

            var effectiveNombreArchivo = nombreArchivo?.Trim();
            if (!string.IsNullOrWhiteSpace(effectiveNombreArchivo)
                && effectiveNombreArchivo.IndexOfAny(InvalidFileNameChars) >= 0)
            {
                AddInvalid(errors, "nombreArchivo contiene caracteres no permitidos");
            }

            return errors;
        }

        /// <summary>Comprueba la elegibilidad del padre sin modificarlo ni exigir formalización para el estado inicial cero.</summary>
        /// <param name="parent">Respuesta leída dentro de la transacción; sus estados null conservan la compatibilidad existente.</param>
        /// <returns>NOT_FOUND si el padre no existe; INACTIVE si el ID no es positivo o hay estado o aprobación negativos; null en los demás casos.</returns>
        public StorageError? ValidateParent(StorageAnexoRespuestaParentValidationRow? parent)
        {
            if (parent == null)
            {
                return _errorFactory.ToStorageError(
                    StorageAnexoRespuestaErrorCatalog.NotFound,
                    "No existe ra_respuesta_radicado para el identificador recibido");
            }

            if (parent.IdRespuestaRadicado <= 0
                || parent.EstadoRespuesta is < 0
                || parent.EstadoAprobacion is < 0)
            {
                return _errorFactory.ToStorageError(
                    StorageAnexoRespuestaErrorCatalog.Inactive,
                    DescribirRestriccionDelPadre(parent));
            }

            return null;
        }

        public IReadOnlyList<StorageError> ValidateSourceOfTruth(
            IReadOnlyList<StorageAnexoRespuestaSchemaColumnRow>? columns)
        {
            if (columns == null || columns.Count == 0)
            {
                return new[]
                {
                    _errorFactory.ToStorageError(
                        StorageAnexoRespuestaErrorCatalog.Invalid,
                        "No fue posible validar la tabla ra_anexos_respuesta")
                };
            }

            var errors = new List<StorageError>();
            var lookup = columns
                .GroupBy(x => x.ColumnName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);

            RequireColumn(errors, lookup, "id_anexo_respuesta", "int", nullable: false, maxLength: null, key: "PRI");
            RequireColumn(errors, lookup, "ra_respuesta_radicado_ID_RESPUESTA_RADICADO", "int", nullable: false, maxLength: null, key: null);
            RequireColumn(errors, lookup, "id_imagen_gabinete", "int", nullable: false, maxLength: null, key: null);
            RequireColumn(errors, lookup, "nombre_gabinete", "varchar", nullable: false, maxLength: MaxNombreGabineteLength, key: null);
            RequireColumn(errors, lookup, "nombre_archivo", "varchar", nullable: false, maxLength: MaxNombreArchivoLength, key: null);

            return errors;
        }

        private static void ValidateRequiredText(
            ICollection<StorageError> errors,
            string? value,
            string field,
            int? maxLength = null)
        {
            var effective = value?.Trim();
            if (string.IsNullOrWhiteSpace(effective))
            {
                AddInvalid(errors, $"{field} es requerido");
                return;
            }

            if (maxLength.HasValue && effective.Length > maxLength.Value)
            {
                AddInvalid(errors, $"{field} supera la longitud maxima de {maxLength.Value}");
            }
        }

        private static void RequireColumn(
            ICollection<StorageError> errors,
            IReadOnlyDictionary<string, StorageAnexoRespuestaSchemaColumnRow> lookup,
            string columnName,
            string dataType,
            bool nullable,
            long? maxLength,
            string? key)
        {
            if (!lookup.TryGetValue(columnName, out var column))
            {
                AddInvalid(errors, $"Falta columna fuente de verdad {columnName}");
                return;
            }

            if (!string.Equals(column.DataType, dataType, StringComparison.OrdinalIgnoreCase))
            {
                AddInvalid(errors, $"Tipo de columna {columnName} no coincide con {dataType}");
            }

            var expectedNullable = nullable ? "YES" : "NO";
            if (!string.Equals(column.IsNullable, expectedNullable, StringComparison.OrdinalIgnoreCase))
            {
                AddInvalid(errors, $"Nulabilidad de columna {columnName} no coincide con {expectedNullable}");
            }

            if (maxLength.HasValue && column.CharacterMaximumLength.GetValueOrDefault() != maxLength.Value)
            {
                AddInvalid(errors, $"Longitud de columna {columnName} no coincide con {maxLength.Value}");
            }

            if (!string.IsNullOrWhiteSpace(key)
                && !string.Equals(column.ColumnKey, key, StringComparison.OrdinalIgnoreCase))
            {
                AddInvalid(errors, $"Llave de columna {columnName} no coincide con {key}");
            }
        }

        private static void AddInvalid(ICollection<StorageError> errors, string detail)
        {
            errors.Add(new StorageError
            {
                Code = StorageAnexoRespuestaErrorCatalog.Invalid,
                Message = StorageErrorResponseFactory.Sanitize(detail),
                Phase = StoragePhase.Validation
            });
        }

        /// <summary>Describe la restricción efectiva del padre sin equiparar preparación o un estado desconocido con anulación.</summary>
        /// <param name="parent">Padre ya rechazado por identificador, estado de respuesta o aprobación restrictivos.</param>
        /// <returns>Detalle controlado de la restricción, sin SQL, datos documentales ni inferencias sobre nombres de estados negativos.</returns>
        private static string DescribirRestriccionDelPadre(StorageAnexoRespuestaParentValidationRow parent)
        {
            if (parent.IdRespuestaRadicado <= 0)
            {
                return "No se pudo identificar la respuesta a la que se quiere adjuntar el documento.";
            }

            if (parent.EstadoRespuesta is < 0)
            {
                return "El estado de la respuesta asociada no permite adjuntar documentos.";
            }

            if (parent.EstadoAprobacion < 0)
            {
                return "La respuesta asociada tiene un estado de aprobacion que no permite anexos. Verifica o actualiza la aprobacion antes de adjuntar documentos.";
            }

            return "La respuesta asociada no esta habilitada para recibir anexos. Verifica su estado antes de adjuntar documentos.";
        }
    }
}
