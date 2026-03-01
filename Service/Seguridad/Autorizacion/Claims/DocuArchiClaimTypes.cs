using MiApp.DTOs.DTOs.Autenticacion;
using System;
using System.Collections.Generic;
using System.Text;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Claims
{
   
    public static class DocuArchiClaimTypes
    {
        public const string permisos = "perm"; // <- claim principal
        public const string usuarioId = "uid";
        public const string empresaId = "emp";
        public const string modulo = "mod";
        public const string dbAlias = "db";
        public const string login= "login";
        public const string email= "email";
        public const string nombre= "name";
       

    }

}
