using MiApp.Repository.ErrorController;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace MiApp.Services.Service.Seguridad.PasswordPolice
{
    public interface IPasswordPolicyValidator {
        List<ValidationError> Validate(string password);
    }
    public  class PasswordPolicyValidator: IPasswordPolicyValidator
    {
        public  List<ValidationError> Validate(string password)
        {
            var errors = new List<ValidationError>();

            if (string.IsNullOrWhiteSpace(password))
            {
                errors.Add(ValidationHelper.CreateError(
                    "Password", "La contraseña es obligatoria", "Required", ""
                ));
                return errors;
            }

            if (password.Length < 10)
                errors.Add(ValidationHelper.CreateError(
                    "Password", "Debe tener mínimo 10 caracteres", "Length", password.Length
                ));

            if (!Regex.IsMatch(password, "[A-Z]"))
                errors.Add(ValidationHelper.CreateError(
                    "Password", "Debe contener al menos una mayúscula", "Uppercase", ""
                ));

            if (!Regex.IsMatch(password, "[a-z]"))
                errors.Add(ValidationHelper.CreateError(
                    "Password", "Debe contener al menos una minúscula", "Lowercase", ""
                ));

            if (!Regex.IsMatch(password, "[0-9]"))
                errors.Add(ValidationHelper.CreateError(
                    "Password", "Debe contener al menos un número", "Numeric", ""
                ));

            if (!Regex.IsMatch(password, "[^a-zA-Z0-9]"))
                errors.Add(ValidationHelper.CreateError(
                    "Password", "Debe contener un carácter especial", "Special", ""
                ));

            return errors;
        }
    }

}
