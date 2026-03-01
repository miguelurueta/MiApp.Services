using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using System;
using System.Collections.Generic;
using System.Text;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Test
{
    public static class PermissionCsvBuilder
    {
        public static byte[] Build(TestUserClaimResponseDTO dto)
        {
            var sb = new StringBuilder();

            sb.AppendLine("Modulo,Claim,Table,Field,Description");

            foreach (var p in dto.CatalogoAplicado)
            {
                sb.AppendLine(
                    $"{p.Modulo}," +
                    $"{p.Claim}," +
                    $"{p.Table}," +
                    $"{p.Field}," +
                    $"\"{p.Description}\""
                );
            }

            return Encoding.UTF8.GetBytes(sb.ToString());
        }
    }

}
