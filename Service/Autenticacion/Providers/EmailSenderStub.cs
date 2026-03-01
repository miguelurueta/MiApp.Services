using System;
using System.Collections.Generic;
using System.Text;

namespace MiApp.Services.Service.Autenticacion.Providers
{
    public interface IEmailSender
    {
        Task SendAsync(string to, string subject, string body);
    }

    public class EmailSenderStub : IEmailSender
    {
        public Task SendAsync(string to, string subject, string body)
        {
            // TODO: integrar proveedor real
            return Task.CompletedTask;
        }
    }
}
