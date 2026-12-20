using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Auditoria;
using BolaoVille.Services.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace BolaoVille.Controllers
{
    /// <summary>Entrada e saída da administração (senha única do administrador).</summary>
    [Authorize]
    [Route("Admin/[action]")]
    public class AcessoController : Controller
    {
        public const string PoliticaLogin = "login";

        private readonly AdminOptions _admin;
        private readonly IAlteracaoRepository _alteracoes;
        private readonly IOrigemAlteracao _origem;
        private readonly ILogger<AcessoController> _logger;

        public AcessoController(IOptions<AdminOptions> admin, IAlteracaoRepository alteracoes, IOrigemAlteracao origem,
            ILogger<AcessoController> logger)
        {
            _admin = admin.Value;
            _alteracoes = alteracoes;
            _origem = origem;
            _logger = logger;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Entrar(string returnUrl)
        {
            return View(new EntrarViewModel { ReturnUrl = returnUrl, SenhaConfigurada = _admin.Configurado });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(PoliticaLogin)]
        public async Task<IActionResult> Entrar(EntrarViewModel modelo)
        {
            modelo.SenhaConfigurada = _admin.Configurado;

            if (!_admin.Configurado || !ModelState.IsValid)
            {
                return View(modelo);
            }

            if (!SenhaConfere(modelo.Senha, _admin.Senha))
            {
                _logger.LogWarning("Tentativa de acesso à administração com senha incorreta de {Ip}", HttpContext.Connection.RemoteIpAddress);
                _alteracoes.RegistrarEntrada(aceita: false, _origem);
                ModelState.AddModelError(string.Empty, "Senha incorreta.");
                return View(modelo);
            }

            var identidade = new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Name, "Administrador"), new Claim(ClaimTypes.Role, "Admin") },
                CookieAuthenticationDefaults.AuthenticationScheme);

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identidade));

            var recusadas = _alteracoes.RegistrarEntrada(aceita: true, _origem);

            if (recusadas.Count > 0)
            {
                TempData["Erro"] = AvisoSenhasIncorretas(recusadas);
            }

            return Url.IsLocalUrl(modelo.ReturnUrl) ? LocalRedirect(modelo.ReturnUrl) : RedirectToAction(nameof(AdminController.Index), "Admin");
        }

        /// <summary>"3 tentativas com senha incorreta desde a última entrada (a mais recente em 19/12/2026 08:30, do IP 1.2.3.4)."</summary>
        public static string AvisoSenhasIncorretas(IReadOnlyList<RegistroAlteracao> recusadas)
        {
            var ultima = recusadas[0];
            var quando = ultima.NoBrasil.ToString("dd/MM/yyyy HH:mm", Brasil.Cultura);
            var ips = recusadas.Select(r => r.Ip).Where(ip => !string.IsNullOrEmpty(ip)).Distinct().ToList();
            var origem = ips.Count switch
            {
                0 => string.Empty,
                1 => $", do IP {ips[0]}",
                _ => $", de {ips.Count} IPs diferentes"
            };
            var quantas = recusadas.Count == 1 ? "1 tentativa" : $"{recusadas.Count} tentativas";

            return $"{quantas} de entrar com senha incorreta desde a última entrada (a mais recente em {quando}{origem}). " +
                "Veja no registro de alterações. Se não foi você, troque a senha.";
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Sair()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Index", "Home");
        }

        /// <summary>Compara em tempo constante para não vazar informação pela duração.</summary>
        private static bool SenhaConfere(string informada, string esperada) =>
            CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(informada ?? string.Empty)),
                SHA256.HashData(Encoding.UTF8.GetBytes(esperada ?? string.Empty)));
    }
}
