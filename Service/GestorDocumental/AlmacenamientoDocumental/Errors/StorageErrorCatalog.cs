using System;
using System.Collections.Generic;
using System.Linq;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors
{
    public static class StorageErrorCatalog
    {
        public const string RequestNull = "STO-VAL-REQUEST-NULL";
        public const string AliasRequired = "STO-AUTH-ALIAS-REQUIRED";
        public const string UserUnresolved = "STO-AUTH-USER-UNRESOLVED";
        public const string FeatureDisabled = "STO-BIZ-FEATURE-DISABLED";
        public const string GabineteRequired = "STO-VAL-GABINETE-REQUIRED";
        public const string DocumentosRequired = "STO-VAL-DOCUMENTOS-REQUIRED";
        public const string RutaTemporalRequired = "STO-TMP-ROUTE-REQUIRED";
        public const string TemporaryFileNotFound = "STO-TMP-FILE-NOT-FOUND";
        public const string CampoObligatorio = "STO-VAL-CAMPO-OBLIGATORIO";
        public const string CampoTipoInvalido = "STO-META-CAMPO-TIPO-INVALIDO";
        public const string ExtensionNotAllowed = "STO-BIZ-EXTENSION-NOT-ALLOWED";
        public const string TrdRequired = "STO-BIZ-TRD-REQUIRED";
        public const string ExpedienteRequired = "STO-BIZ-EXPEDIENTE-REQUIRED";
        public const string TransactionFailed = "STO-DB-TRANSACTION-FAILED";
        public const string FileSystemCopyFailed = "STO-FS-COPY-FAILED";
        public const string XmlWriteFailed = "STO-XML-WRITE-FAILED";
        public const string CompensationPersisted = "STO-COMP-PERSISTED";
        public const string CompensationFailed = "STO-COMP-FAILED";
        public const string UnexpectedError = "STO-UNEXPECTED-ERROR";
        public const string StorageValidationFailed = "STO-VAL-STORAGE-INVALID";
        public const string InvalidChunk = "STO-TMP-CHUNK-INVALID";
        public const string TemporaryUploadFailed = "STO-TMP-UPLOAD-FAILED";
        public const string CabinetIndexSeedInvalid = "CABIDX_SEED_INVALID";
        public const string CabinetIndexSeedProviderRequired = "CABIDX_SEED_PROVIDER_REQUIRED";
        public const string CabinetIndexSeedVersionUnsupported = "CABIDX_SEED_VERSION_UNSUPPORTED";
        public const string CabinetIndexSeedPayloadInvalid = "CABIDX_SEED_PAYLOAD_INVALID";
        public const string CabinetIndexPolicyNotFound = "CABIDX_POLICY_NOT_FOUND";
        public const string CabinetIndexPolicyAmbiguous = "CABIDX_POLICY_AMBIGUOUS";
        public const string CabinetIndexProviderNotFound = "CABIDX_PROVIDER_NOT_FOUND";
        public const string CabinetIndexProviderDuplicated = "CABIDX_PROVIDER_DUPLICATED";
        public const string CabinetIndexParametersInvalid = "CABIDX_PARAMETERS_INVALID";
        public const string CabinetIndexEffectiveFieldsInvalid = "CABIDX_EFFECTIVE_FIELDS_INVALID";

        private static readonly IReadOnlyDictionary<string, StorageErrorDescriptor> Descriptors =
            new[]
            {
                D(RequestNull, "Validation", "UseCase", "Storage request is null", "La solicitud de almacenamiento esta vacia", "El frontend envio body null o mal formado.", "Reintentar enviando el payload de almacenamiento completo.", 400, "validation"),
                D(AliasRequired, "Security", "Controller", "Storage alias claim is missing", "No fue posible identificar la base de datos de trabajo", "El JWT no contiene el claim defaulalias o llego vacio.", "Validar sesion del usuario y claims emitidos por autenticacion.", 400, "validation"),
                D(UserUnresolved, "Security", "Controller", "Storage user context is missing", "No fue posible identificar el usuario autenticado", "El JWT no contiene usuarioid/login valido o el contexto actual no pudo resolverlo.", "Validar sesion y claims del usuario autenticado.", 400, "validation"),
                D(FeatureDisabled, "Business", "Controller", "StorageEngineV2 feature flag is disabled", "El almacenamiento documental no esta habilitado en este ambiente", "La bandera StorageEngineV2 esta deshabilitada y no existe adaptador legacy activo.", "Habilitar StorageEngineV2 o configurar ruta de rollback operacional.", 400, "feature_disabled"),
                D(GabineteRequired, "Validation", "Validation", "Storage gabinete is required", "Debe indicar el gabinete donde se almacenara el documento", "nombreGabinete llego vacio o null.", "Seleccionar gabinete antes de almacenar.", 400, "validation"),
                D(DocumentosRequired, "Validation", "Validation", "Storage document list is required", "Debe adjuntar al menos un documento para almacenar", "La lista documentos llego vacia o null.", "Adjuntar al menos un archivo temporal completado.", 400, "validation"),
                D(RutaTemporalRequired, "Validation", "TemporaryUpload", "Temporary upload route is required", "Debe completar la carga temporal antes de almacenar el documento", "rutaTemporalId llego vacio o no fue generado por upload temporal.", "Ejecutar init/upload/complete antes del almacenamiento final.", 400, "validation"),
                D(TemporaryFileNotFound, "Validation", "TemporaryUpload", "Temporary upload file was not found", "No se encontro el archivo temporal cargado", "archivoTemporalId no existe, expiro o pertenece a otro usuario.", "Volver a cargar el archivo y repetir el almacenamiento.", 400, "validation"),
                D(CampoObligatorio, "Validation", "Metadata", "Required gabinete field is missing", "Debe completar los campos obligatorios del gabinete", "Un campo dinamico marcado como obligatorio llego sin valor.", "Completar los campos requeridos antes de almacenar.", 400, "validation"),
                D(CampoTipoInvalido, "Validation", "Metadata", "Gabinete field type is invalid", "El valor de un campo no cumple el tipo esperado", "El valor enviado no coincide con el tipo configurado para el campo dinamico.", "Corregir el formato del campo indicado.", 400, "validation"),
                D(ExtensionNotAllowed, "Business", "Validation", "Storage file extension is not allowed", "El tipo de archivo no esta permitido para este gabinete", "La extension del documento no esta permitida por configuracion.", "Usar un formato permitido o ajustar la configuracion del gabinete.", 409, "business"),
                D(TrdRequired, "Business", "TRD", "TRD data is required", "Debe seleccionar la informacion TRD requerida", "La opcion de TRD esta activa pero faltan identificadores TRD.", "Seleccionar area, serie, subserie y tipo documental segun aplique.", 409, "business"),
                D(ExpedienteRequired, "Business", "Expediente", "Expediente data is required", "Debe seleccionar el expediente requerido", "La opcion de expediente esta activa pero faltan datos de expediente.", "Seleccionar expediente, tipo o clase requerida.", 409, "business"),
                D(TransactionFailed, "Infrastructure", "Transaction", "Storage database transaction failed", "No fue posible completar el almacenamiento. Intente nuevamente", "Fallo una operacion transaccional de base de datos.", "Revisar logs con requestId y reintentar si la condicion fue transitoria.", 500, "error"),
                D(FileSystemCopyFailed, "Infrastructure", "FileSystem", "Storage physical file phase failed", "No fue posible guardar fisicamente el archivo", "Fallo copia, ruta fisica, metadata o fase fisica posterior a DB.", "Revisar permisos/rutas de almacenamiento y logs por requestId.", 500, "error"),
                D(XmlWriteFailed, "Infrastructure", "Xml", "Storage XML write failed", "No fue posible actualizar el indice documental", "Fallo escritura o validacion de XML/indice de expediente.", "Revisar disponibilidad de ruta XML y consistencia de expediente.", 500, "error"),
                D(CompensationPersisted, "Infrastructure", "Compensation", "Storage compensation was persisted", "El almacenamiento quedo en revision tecnica", "Ocurrio fallo post-commit y la compensacion quedo registrada.", "Revisar auditoria/compensacion con requestId antes de reintentar.", 500, "error"),
                D(CompensationFailed, "Infrastructure", "Compensation", "Storage compensation failed", "El almacenamiento requiere revision tecnica manual", "Fallo la compensacion posterior a un error fisico.", "Escalar a soporte tecnico con requestId e idAlmacen si existe.", 500, "error"),
                D(UnexpectedError, "Error", "Unexpected", "Unexpected storage error", "Ocurrio un error inesperado durante el almacenamiento del documento", "Excepcion no controlada en controller/use case/orquestador.", "Revisar logs por requestId y reportar el caso si persiste.", 500, "error"),
                D(StorageValidationFailed, "Validation", "Validation", "Storage validation pipeline failed", "La solicitud no cumple las validaciones requeridas para almacenar", "Un validador del pipeline retorno un codigo no catalogado.", "Corregir los datos indicados y repetir la operacion.", 400, "validation"),
                D(InvalidChunk, "Validation", "TemporaryUpload", "Temporary upload chunk request is invalid", "El fragmento de archivo enviado no es valido", "Faltan headers requeridos, Content-Length o indices de chunk validos.", "Enviar el chunk con headers y numeracion correcta.", 400, "validation"),
                D(TemporaryUploadFailed, "Validation", "TemporaryUpload", "Temporary upload operation failed", "No fue posible procesar la carga temporal del archivo", "Fallo init, status, complete o cancel de upload temporal.", "Validar datos de carga temporal y reintentar.", 400, "validation"),
                D(CabinetIndexSeedInvalid, "Validation", "CabinetIndex", "Cabinet index seed is invalid", "Los parametros de indexacion del gabinete no son validos", "CabinetIndexSeed llego inconsistente.", "Validar SourceModule, ProviderKey, Version y Payload.", 400, "validation"),
                D(CabinetIndexSeedProviderRequired, "Validation", "CabinetIndex", "Cabinet index ProviderKey is required", "Debe indicar el provider de indexacion del gabinete", "CabinetIndexSeed.ProviderKey llego vacio.", "Enviar ProviderKey valido o retirar CabinetIndexSeed.", 400, "validation"),
                D(CabinetIndexSeedVersionUnsupported, "Validation", "CabinetIndex", "Cabinet index seed version is unsupported", "La version del payload de indexacion no es soportada", "CabinetIndexSeed.Version no usa semver estricto o no esta soportada.", "Enviar Version con formato 1.0.0 y version soportada.", 400, "validation"),
                D(CabinetIndexSeedPayloadInvalid, "Validation", "CabinetIndex", "Cabinet index payload is invalid", "El payload especializado de indexacion no es valido", "Payload contiene propiedades no permitidas, fisicas o duplicadas con el contrato comun.", "Enviar solo parametros especializados permitidos por el provider.", 400, "validation"),
                D(CabinetIndexPolicyNotFound, "Validation", "CabinetIndex", "Cabinet index policy was not found", "No se encontro politica de indexacion para el gabinete", "No existe policy compatible con el contexto recibido.", "Configurar policy del provider o retirar CabinetIndexSeed.", 400, "validation"),
                D(CabinetIndexPolicyAmbiguous, "Validation", "CabinetIndex", "Cabinet index policy is ambiguous", "Existe mas de una politica de indexacion aplicable", "La configuracion permite multiples policies para la misma operacion.", "Corregir configuracion para que solo aplique una policy.", 400, "validation"),
                D(CabinetIndexProviderNotFound, "Validation", "CabinetIndex", "Cabinet index provider was not found", "No se encontro provider de indexacion para el gabinete", "ProviderKey no tiene implementacion registrada en DI.", "Registrar provider o usar un ProviderKey soportado.", 400, "validation"),
                D(CabinetIndexProviderDuplicated, "Validation", "CabinetIndex", "Cabinet index provider is duplicated", "Existe mas de un provider de indexacion aplicable", "Hay providers duplicados registrados para el mismo ProviderKey.", "Corregir DI/configuracion de providers.", 400, "validation"),
                D(CabinetIndexParametersInvalid, "Validation", "CabinetIndex", "Cabinet index parameters are invalid", "Los parametros de indexacion no son validos", "El contexto de ejecucion del provider esta incompleto.", "Validar contrato comun y payload especializado.", 400, "validation"),
                D(CabinetIndexEffectiveFieldsInvalid, "Validation", "CabinetIndex", "Cabinet index effective fields are invalid", "Los campos finales de indexacion no son validos", "La resolucion o merge de campos efectivos fallo.", "Revisar provider, ownership policy y campos enviados.", 400, "validation")
            }.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyCollection<StorageErrorDescriptor> All => Descriptors.Values.ToArray();

        public static StorageErrorDescriptor Resolve(string? code)
        {
            if (!string.IsNullOrWhiteSpace(code) && Descriptors.TryGetValue(code.Trim(), out var descriptor))
            {
                return descriptor;
            }

            return Descriptors[UnexpectedError];
        }

        public static string NormalizeValidationCode(string? code, string? message = null)
        {
            if (!string.IsNullOrWhiteSpace(code) && Descriptors.ContainsKey(code.Trim()))
            {
                return code.Trim();
            }

            var source = $"{code} {message}".ToUpperInvariant();
            if (source.Contains("DOC_REQUIRED") || source.Contains("DOCUMENTO"))
            {
                return DocumentosRequired;
            }

            if (source.Contains("TEMPORAL") || source.Contains("ARCHIVO"))
            {
                return TemporaryFileNotFound;
            }

            if (source.Contains("TRD") || source.Contains("SERIE") || source.Contains("SUBSERIE"))
            {
                return TrdRequired;
            }

            if (source.Contains("EXPEDIENTE"))
            {
                return ExpedienteRequired;
            }

            if (source.Contains("EXTENSION") || source.Contains("EXTENSIÓN"))
            {
                return ExtensionNotAllowed;
            }

            if (source.Contains("TIPO"))
            {
                return CampoTipoInvalido;
            }

            if (source.Contains("OBLIGATORIO") || source.Contains("REQUIRED"))
            {
                return CampoObligatorio;
            }

            return StorageValidationFailed;
        }

        private static StorageErrorDescriptor D(
            string code,
            string type,
            string phase,
            string technicalMessage,
            string userMessage,
            string probableCause,
            string suggestedAction,
            int httpStatus,
            string metaStatus)
        {
            return new StorageErrorDescriptor
            {
                Code = code,
                Type = type,
                Phase = phase,
                TechnicalMessage = technicalMessage,
                UserMessage = userMessage,
                ProbableCause = probableCause,
                SuggestedAction = suggestedAction,
                HttpStatus = httpStatus,
                MetaStatus = metaStatus
            };
        }
    }
}
