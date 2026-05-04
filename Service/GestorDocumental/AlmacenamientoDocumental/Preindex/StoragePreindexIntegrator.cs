using System;
using System.Collections.Generic;
using System.Linq;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Preindex
{
    public sealed class StoragePreindexIntegrator : IStoragePreindexIntegrator
    {
        public void Integrate(StorageContext context, StoragePreindexResult preindex)
        {
            var command = context.Command ?? throw new InvalidOperationException("PREINDEX_CONTEXT_INVALID");
            var campos = command.CamposIndexacion?.ToList() ?? new List<CampoIndexacionDto>();

            if (campos.Count == 0)
            {
                throw new InvalidOperationException("PREINDEX_FIELDS_EMPTY");
            }

            if (preindex.Values.Count != campos.Count)
            {
                throw new InvalidOperationException("PREINDEX_FIELDS_MISMATCH");
            }

            var merged = new List<CampoIndexacionDto>(campos.Count);
            for (var i = 0; i < campos.Count; i++)
            {
                var current = campos[i];
                var existingValue = current.Valor?.Trim();
                var preindexValue = preindex.Values[i]?.Trim();

                merged.Add(new CampoIndexacionDto
                {
                    NombreCampo = current.NombreCampo,
                    EsObligatorio = current.EsObligatorio,
                    Valor = string.IsNullOrWhiteSpace(existingValue) ? preindexValue : existingValue
                });
            }

            context.EffectiveCamposIndexacion = merged;
        }
    }
}
