using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Runtime.Versioning;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Protege únicamente el soporte propio de tipologías; no configura almacenamiento ni sus archivos.</summary>
internal static class ProteccionArchivosTipologia
{
    /// <summary>Exige recursos físicos existentes y rechaza enlaces/reparse points en toda su ascendencia.</summary>
    /// <param name="ruta">Ruta canónica acreditada por servidor, nunca un valor libre del cuerpo HTTP.</param>
    internal static void ValidarArchivoFisico(string ruta)
    {
        if (!File.Exists(ruta)) throw new IOException("TIPDOC_XML_ABSENT");
        ValidarAscendenciaFisica(ruta);
    }

    /// <summary>Impide redirigir el soporte operativo fuera de su ubicación mediante enlaces de directorio.</summary>
    /// <param name="ruta">Archivo o directorio existente cuya ascendencia se inspecciona.</param>
    internal static void ValidarAscendenciaFisica(string ruta)
    {
        for (string? actual = ruta; actual is not null; actual = Path.GetDirectoryName(actual))
            if ((File.GetAttributes(actual) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("TIPDOC_XML_LINK_UNSUPPORTED");
    }

    /// <summary>Crea un directorio protegido desde su creación y comprueba permisos si ya existe.</summary>
    /// <param name="ruta">Directorio propio bajo el padre del XML.</param>
    /// <param name="xml">XML existente del que se copia la DACL; no se modifica su seguridad.</param>
    internal static void AcreditarDirectorioProtegido(string ruta, string xml)
    {
        if (OperatingSystem.IsWindows())
        {
            var origen = new FileInfo(xml).GetAccessControl(AccessControlSections.Access);
            var seguridad = new DirectorySecurity();
            seguridad.SetSecurityDescriptorSddlForm(origen.GetSecurityDescriptorSddlForm(AccessControlSections.Access), AccessControlSections.Access);
            seguridad.SetAccessRuleProtection(true, true);
            var permisosEsperados = NormalizarPermisosAcceso(seguridad);
            new DirectoryInfo(ruta).Create(seguridad);
            ValidarAscendenciaFisica(ruta);
            var actual = new DirectoryInfo(ruta).GetAccessControl(AccessControlSections.Access);
            if (!actual.AreAccessRulesProtected || !actual.AreAccessRulesCanonical || NormalizarPermisosAcceso(actual) != permisosEsperados)
                throw new UnauthorizedAccessException("TIPDOC_RECOVERY_ACL_MISMATCH");
        }
        else
        {
            Directory.CreateDirectory(ruta, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            ValidarAscendenciaFisica(ruta);
            if (File.GetUnixFileMode(ruta) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
                throw new UnauthorizedAccessException("TIPDOC_RECOVERY_MODE_MISMATCH");
        }
    }

    /// <summary>Copia la protección del XML al archivo operativo antes de escribir contenido.</summary>
    /// <param name="ruta">Archivo nuevo propio abierto dentro del directorio protegido.</param>
    /// <param name="xml">XML acreditado del que se conserva el nivel de acceso.</param>
    internal static void ProtegerArchivoOperativo(string ruta, string xml)
    {
        if (OperatingSystem.IsWindows())
        {
            var seguridad = new FileInfo(xml).GetAccessControl(AccessControlSections.Access);
            seguridad.SetAccessRuleProtection(true, true);
            var permisosEsperados = NormalizarPermisosAcceso(seguridad);
            new FileInfo(ruta).SetAccessControl(seguridad);
            var actual = new FileInfo(ruta).GetAccessControl(AccessControlSections.Access);
            if (!actual.AreAccessRulesProtected || !actual.AreAccessRulesCanonical || NormalizarPermisosAcceso(actual) != permisosEsperados)
                throw new UnauthorizedAccessException("TIPDOC_RECOVERY_FILE_ACL_MISMATCH");
        }
        else File.SetUnixFileMode(ruta, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <summary>Obtiene una huella estable sin registrar contenido, rutas ni datos del documento.</summary>
    /// <param name="contenido">Bytes del material que se quiere contrastar.</param>
    /// <returns>SHA256 hexadecimal en mayúsculas.</returns>
    internal static string CalcularHash(ReadOnlySpan<byte> contenido) => Convert.ToHexString(SHA256.HashData(contenido));

    /// <summary>Compara permisos por identidad y tipo después de convertir herencia a reglas explícitas; rechaza ACE no acreditables.</summary>
    /// <param name="seguridad">DACL de archivo o directorio; Windows puede unir máscaras de una misma identidad al persistirla.</param>
    /// <returns>Representación privada ordenada de permisos, conservando denegaciones y flags sin publicar identidades.</returns>
    [SupportedOSPlatform("windows")]
    private static string NormalizarPermisosAcceso(FileSystemSecurity seguridad)
    {
        var reglas = new RawSecurityDescriptor(seguridad.GetSecurityDescriptorBinaryForm(), 0).DiscretionaryAcl
            ?? throw new UnauthorizedAccessException("TIPDOC_RECOVERY_DACL_REQUIRED");
        var permisos = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var regla in reglas)
        {
            if (regla is not CommonAce { IsCallback: false } comun ||
                comun.AceQualifier is not (AceQualifier.AccessAllowed or AceQualifier.AccessDenied))
                throw new UnauthorizedAccessException("TIPDOC_RECOVERY_ACE_UNSUPPORTED");
            var clave = comun.SecurityIdentifier.Value + "|" + comun.AceQualifier + "|" + (comun.AceFlags & ~AceFlags.Inherited);
            permisos.TryGetValue(clave, out var mascara);
            permisos[clave] = mascara | comun.AccessMask;
        }
        return string.Join(";", permisos.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + ":" + x.Value.ToString("X8")));
    }
}
