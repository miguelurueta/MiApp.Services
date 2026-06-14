using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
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
namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Preindex
{
    public sealed class StoragePreindexIntegrator : IStoragePreindexIntegrator
    {
        public void Integrate(StorageContext context, StoragePreindexResult preindex)
        {
            var command = context.Command ?? throw new InvalidOperationException("PREINDEX_CONTEXT_INVALID");
            var campos = command.StorageCamposIndexacion?.ToList() ?? new List<StorageIndexFieldInputModel>();

            if (campos.Count == 0)
            {
                throw new InvalidOperationException("PREINDEX_FIELDS_EMPTY");
            }

            if (preindex.Values.Count != campos.Count)
            {
                throw new InvalidOperationException("PREINDEX_FIELDS_MISMATCH");
            }

            var merged = new List<StorageIndexFieldInputModel>(campos.Count);
            for (var i = 0; i < campos.Count; i++)
            {
                var current = campos[i];
                var existingValue = current.Valor?.Trim();
                var preindexValue = preindex.Values[i]?.Trim();

                merged.Add(new StorageIndexFieldInputModel
                {
                    NombreCampo = current.NombreCampo,
                    EsObligatorio = current.EsObligatorio,
                    Valor = string.IsNullOrWhiteSpace(existingValue) ? preindexValue : existingValue
                });
            }

            context.StorageEffectiveCamposIndexacion = merged;
        }
    }
}
