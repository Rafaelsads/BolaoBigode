using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Services.Bolao;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.IO;

namespace BolaoVille.Controllers
{
    /// <summary>
    /// "Baixar cópia dos dados": o ZIP com os CSV das tabelas e os PDFs dos
    /// comprovantes, para o administrador guardar onde quiser. Não depende da
    /// hospedagem; para restaurar o banco, o caminho continua sendo o backup dela.
    /// </summary>
    [Authorize]
    public class CopiaController : Controller
    {
        private readonly CopiaDosDados _copia;
        private readonly BolaoOptions _bolao;
        private readonly ILogger<CopiaController> _logger;

        public CopiaController(CopiaDosDados copia, IOptions<BolaoOptions> bolao, ILogger<CopiaController> logger)
        {
            _copia = copia;
            _bolao = bolao.Value;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Baixar()
        {
            var geradaEm = Brasil.Agora();

            // Montado num arquivo temporário (os PDFs podem somar vários MB), apagado ao fechar.
            var arquivo = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);

            try
            {
                _copia.Gravar(arquivo, _bolao.Nome, geradaEm);
                arquivo.Position = 0;
            }
            catch
            {
                arquivo.Dispose();
                throw;
            }

            _logger.LogInformation("Cópia dos dados baixada ({Tamanho} bytes) de {Ip}", arquivo.Length, HttpContext.Connection.RemoteIpAddress);
            return File(arquivo, "application/zip", CopiaDosDados.NomeDoArquivo(_bolao.Nome, geradaEm));
        }
    }
}
