namespace MiApp.Repository.Repositorio.Radicador.Tramite
{
    public interface IRegistroGeneralBuilder
    {
        RegistroGeneralBuildResult Build(
            int idPlantilla,
            int idRadicadoPlantilla,
            string nombrePlantilla,
            string consecutivoRadTexto,
            string consecutivoCodBarraTexto);
    }

    public sealed class RegistroGeneralBuilder : IRegistroGeneralBuilder
    {
        public RegistroGeneralBuildResult Build(
            int idPlantilla,
            int idRadicadoPlantilla,
            string nombrePlantilla,
            string consecutivoRadTexto,
            string consecutivoCodBarraTexto)
        {
            try
            {
                var campos = new List<RegistroGeneralCampo>
                {
                    new(idPlantilla, "system_plantilla_radicado_id_plantilla", "System_Plantilla_Radicado_id_Plantilla", "id_plantilla"),
                    new(idRadicadoPlantilla, "id_radicado_plantilla", "id_radicado"),
                    new(nombrePlantilla, "nombre_plantilla", "Nombre_Plantilla", "nombre_plantilla_radicado", "Nombre_plantilla_radicado"),
                    new(consecutivoRadTexto, "consecutivo", "Consecutivo_Rad"),
                    new(consecutivoCodBarraTexto, "codbarra", "Consecutivo_CodBarra"),
                    new(1, "flag_flow", "Flag_Flow")
                };

                return new RegistroGeneralBuildResult(campos);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"RegistroGeneralBuilder.Build fallo: {ex.Message}", ex);
            }
        }
    }

    public sealed class RegistroGeneralBuildResult
    {
        public RegistroGeneralBuildResult(IReadOnlyList<RegistroGeneralCampo> campos)
        {
            Campos = campos;
        }

        public IReadOnlyList<RegistroGeneralCampo> Campos { get; }
    }

    public sealed class RegistroGeneralCampo
    {
        public RegistroGeneralCampo(object? valor, params string[] candidatos)
        {
            Valor = valor;
            Candidatos = candidatos
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .ToArray();
        }

        public object? Valor { get; }
        public IReadOnlyList<string> Candidatos { get; }
    }
}
