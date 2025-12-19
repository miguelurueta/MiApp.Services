using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiApp.Services.Service.General
{
    public interface IGenerycService {
        bool CompararValorExacto(string valorBD, string valorUsuario);
    }

    public class GenerycService : IGenerycService
    {
        public bool CompararValorExacto(string valorBD, string valorUsuario)
        {
            try
            {
                if (valorBD == null || valorUsuario == null)
                {
                    return false;
                }

                // Comparación exacta, sensible a mayúsculas/minúsculas
                return string.Compare(valorBD, valorUsuario, StringComparison.Ordinal) == 0;
            }
            catch
            {
                // Si ocurre cualquier excepción, retornamos falso
                return false;
            }
        }

    }
}
