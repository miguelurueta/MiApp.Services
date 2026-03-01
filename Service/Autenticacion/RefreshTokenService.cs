using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.Models.Models.Auntetnicacion;
using System.Security.Cryptography;
using System.Text;

namespace MiApp.Services.Service.Autenticacion
{
    public interface IRefreshTokenService
    {
        RefreshToken CrearRefreshToken(int usuarioId);
        Task<(bool Success, RefreshTokenResultDTO Data)> ValidarYRotarAsync(string refreshToken);
        Task RevocarAsync(string refreshToken);
    }

    //public class RefreshTokenService : IRefreshTokenService
    //{
    //    private readonly IRepositoryRefreshToken _repo;
    //    private readonly IUsuarioRepository _usuarioRepo;

    //    public RefreshTokenService(
    //        IRepositoryRefreshToken repo,
    //        IUsuarioRepository usuarioRepo)
    //    {
    //        _repo = repo;
    //        _usuarioRepo = usuarioRepo;
    //    }

    //    public RefreshToken CrearRefreshToken(int usuarioId)
    //    {
    //        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    //        var entity = new RefreshToken
    //        {
    //            usuarioId = usuarioId,
    //            TokenHash = Hash(token),
    //            Creado = DateTime.UtcNow,
    //            Expira = DateTime.UtcNow.AddDays(15)
    //        };

    //        _repo.Insert(entity);

    //        // ⚠️ Retornas el token PLANO solo una vez
    //        entity.TokenHash = token;
    //        return entity;
    //    }

    //    public async Task<(bool Success, RefreshTokenResultDTO Data)> ValidarYRotarAsync(string refreshToken)
    //    {
    //        var hash = Hash(refreshToken);
    //        var tokenDb = await _repo.GetByHashAsync(hash);

    //        if (tokenDb == null || tokenDb.Revocado != null || tokenDb.Expira < DateTime.UtcNow)
    //            return (false, null!);

    //        // 🔁 Rotación
    //        tokenDb.Revocado = DateTime.UtcNow;

    //        var nuevo = CrearRefreshToken(tokenDb.usuarioId);
    //        tokenDb.ReemplazadoPor = Hash(nuevo.TokenHash);

    //        await _repo.UpdateAsync(tokenDb);

    //        var usuario = await _usuarioRepo.GetUsuarioAutenticado(tokenDb.usuarioId);

    //        return (true, new RefreshTokenResultDTO
    //        {
    //            Usuario = usuario,
    //            NuevoRefreshToken = nuevo.TokenHash,
    //            NuevaExpiracion = nuevo.Expira
    //        });
    //    }

    //    public async Task RevocarAsync(string refreshToken)
    //    {
    //        var hash = Hash(refreshToken);
    //        var tokenDb = await _repo.GetByHashAsync(hash);
    //        if (tokenDb != null)
    //        {
    //            tokenDb.Revocado = DateTime.UtcNow;
    //            await _repo.UpdateAsync(tokenDb);
    //        }
    //    }

    //    private static string Hash(string input)
    //    {
    //        using var sha = SHA256.Create();
    //        return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(input)));
    //    }
    //}
}
