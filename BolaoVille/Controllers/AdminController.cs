using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Comprovantes;
using BolaoVille.Services.Extrato;
using BolaoVille.Services.Resultados;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace BolaoVille.Controllers
{
    /// <summary>Administração do bolão, protegida pela senha única do administrador.</summary>
    [Authorize]
    public class AdminController : Controller
    {
        public const string PoliticaLogin = "login";
        private const long TamanhoMaximoPdf = 20 * 1024 * 1024;
        private const long TamanhoMaximoExtrato = 15 * 1024 * 1024;

        private readonly IConcursoRepository _concursos;
        private readonly ICarteiraRepository _carteiras;
        private readonly IHistoricoSorteiosAdmin _historico;
        private readonly ILeitorExtrato _leitorExtrato;
        private readonly ILeitorComprovante _leitorComprovante;
        private readonly IResultadosOficiais _resultadosOficiais;
        private readonly ConcursoService _servico;
        private readonly AdminOptions _admin;
        private readonly ILogger<AdminController> _logger;

        public AdminController(
            IConcursoRepository concursos,
            ICarteiraRepository carteiras,
            IHistoricoSorteiosAdmin historico,
            ILeitorExtrato leitorExtrato,
            ILeitorComprovante leitorComprovante,
            IResultadosOficiais resultadosOficiais,
            ConcursoService servico,
            IOptions<AdminOptions> admin,
            ILogger<AdminController> logger)
        {
            _concursos = concursos;
            _carteiras = carteiras;
            _historico = historico;
            _leitorExtrato = leitorExtrato;
            _leitorComprovante = leitorComprovante;
            _resultadosOficiais = resultadosOficiais;
            _servico = servico;
            _admin = admin.Value;
            _logger = logger;
        }

        // ------------------------------------------------------------------
        // Acesso
        // ------------------------------------------------------------------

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
                ModelState.AddModelError(string.Empty, "Senha incorreta.");
                return View(modelo);
            }

            var identidade = new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Name, "Administrador"), new Claim(ClaimTypes.Role, "Admin") },
                CookieAuthenticationDefaults.AuthenticationScheme);

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identidade));

            return Url.IsLocalUrl(modelo.ReturnUrl) ? LocalRedirect(modelo.ReturnUrl) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Sair()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Index", "Home");
        }

        // ------------------------------------------------------------------
        // Concursos
        // ------------------------------------------------------------------

        public IActionResult Index()
        {
            return View(_concursos.Listar());
        }

        [HttpGet]
        public IActionResult Novo()
        {
            var modelo = new ConcursoFormViewModel { Proximos = ProximosEmAberto() };

            // Já vem com o próximo concurso da Caixa (a modalidade inicial é a Mega-Sena).
            if (modelo.Proximos.TryGetValue(modelo.Loteria, out var proximo))
            {
                modelo.NumeroConcurso = proximo.Numero;
                modelo.DataSorteio = proximo.Data;
                modelo.Premio = proximo.ValorEstimado;
            }

            return View("Editar", modelo);
        }

        [HttpGet]
        public IActionResult Editar(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            var modelo = ConcursoFormViewModel.De(concurso);
            var oficial = OficialDe(concurso);

            // Sem resultado digitado: sugere o oficial da Caixa pelo nº do concurso.
            if (string.IsNullOrWhiteSpace(modelo.Resultado) && oficial != null)
            {
                modelo.Resultado = oficial.ResultadoOrdenado;
                modelo.ResultadoOficialSugerido = true;
            }

            modelo.ResultadoNoHistorico = ResultadoJaNoHistorico(concurso);
            modelo.Conferencia = _servico.Conferir(concurso, oficial).Conferencia;
            modelo.RateioOficial = oficial?.Rateio.Count > 0;
            PreencherPagamentoPremio(modelo, concurso.Id);
            return View(modelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Salvar(ConcursoFormViewModel modelo)
        {
            var concurso = modelo.Novo ? new Concurso() : _concursos.Obter(modelo.Id);

            if (concurso == null)
            {
                return NotFound();
            }

            modelo.Atual = modelo.Novo ? null : concurso;

            if (modelo.PercentualAdministrador + modelo.PercentualReserva > 100)
            {
                ModelState.AddModelError(nameof(modelo.PercentualReserva), "A soma dos percentuais do administrador e da reserva não pode passar de 100%.");
            }

            // Os jogos vêm dos comprovantes: a modalidade não pode mudar depois deles.
            if (!modelo.Novo && modelo.Loteria != concurso.Loteria && concurso.Jogos.Count > 0)
            {
                ModelState.AddModelError(nameof(modelo.Loteria),
                    "O concurso já tem jogos lidos dos comprovantes. Remova os comprovantes para trocar a modalidade.");
            }

            var resultadoOficial = ModelState.IsValid && modelo.IncluirNoHistorico
                ? ValidarResultadoParaHistorico(modelo)
                : null;

            if (!ModelState.IsValid)
            {
                modelo.ResultadoNoHistorico = !modelo.Novo && ResultadoJaNoHistorico(concurso);
                modelo.Proximos = modelo.Novo ? ProximosEmAberto() : modelo.Proximos;
                if (!modelo.Novo)
                {
                    PreencherPagamentoPremio(modelo, concurso.Id);
                }
                return View("Editar", modelo);
            }

            if (modelo.Novo)
            {
                concurso.Id = ConcursoService.CriarId(modelo.Titulo, _concursos.Listar().Select(c => c.Id));
            }

            modelo.AplicarEm(concurso);
            _concursos.Salvar(concurso);

            var mensagem = modelo.Novo
                ? "Concurso criado. Agora importe os PIX do extrato e envie os comprovantes."
                : "Concurso salvo.";

            if (resultadoOficial != null)
            {
                if (_historico.Contem(concurso.Loteria, concurso.NumeroConcurso, resultadoOficial))
                {
                    mensagem += " O resultado já estava no histórico de sorteios.";
                }
                else
                {
                    var sequencia = _historico.Adicionar(concurso.Loteria, new[] { resultadoOficial }, concurso.NumeroConcurso, concurso.DataSorteio);
                    mensagem += $" Resultado incluído no histórico de sorteios (posição {sequencia}).";
                }
            }

            TempData["Mensagem"] = mensagem;
            return RedirectToAction(nameof(Editar), new { id = concurso.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Excluir(string id)
        {
            _concursos.Excluir(id);
            TempData["Mensagem"] = "Concurso excluído.";
            return RedirectToAction(nameof(Index));
        }

        // ------------------------------------------------------------------
        // Prêmios por faixa
        // ------------------------------------------------------------------

        /// <summary>
        /// Grava o valor do prêmio de cada faixa de acertos (campo vazio = não
        /// informado). Só disponível com jogos e resultado já salvos.
        /// </summary>
        /// <param name="atualizarPremio">Grava o total ganho pelo bolão como prêmio do concurso (base do rateio).</param>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SalvarPremiosFaixa(string id, Dictionary<int, decimal?> valores, bool atualizarPremio)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            var faixas = CatalogoLoterias.Existe(concurso.Loteria)
                ? CatalogoLoterias.Obter(concurso.Loteria).FaixasPremiadas
                : Array.Empty<int>();

            if (!ConcursoFormViewModel.AceitaPremiosFaixa(concurso))
            {
                TempData["Erro"] = "Salve o resultado do sorteio e envie os comprovantes dos jogos antes de informar os prêmios.";
            }
            else if (!ModelState.IsValid)
            {
                TempData["Erro"] = "Informe os valores dos prêmios em reais. Ex.: 1.234,56";
            }
            else if ((valores ?? new()).Any(v => !faixas.Contains(v.Key) || v.Value < 0 || v.Value > 99_999_999_999_999m))
            {
                TempData["Erro"] = "Os valores dos prêmios devem ser maiores ou iguais a zero.";
            }
            else
            {
                var informados = (valores ?? new())
                    .Where(v => v.Value.HasValue)
                    .ToDictionary(v => v.Key, v => v.Value.Value);
                var oficial = OficialDe(concurso);
                var comRateio = oficial?.Rateio.Count > 0;

                _concursos.DefinirPremiosFaixa(id, informados);
                var mensagem = informados.Count == 0
                    ? comRateio ? "Valores do rateio oficial da Caixa em uso." : "Valores dos prêmios removidos."
                    : $"Valores dos prêmios salvos para {informados.Count} faixa(s).";

                if (atualizarPremio && (informados.Count > 0 || comRateio))
                {
                    concurso.PremiosFaixa = informados;
                    var conferencia = _servico.Conferir(concurso, oficial).Conferencia;

                    if (conferencia != null)
                    {
                        concurso.Premio = conferencia.TotalPremio;
                        _concursos.Salvar(concurso);
                        mensagem += $" Prêmio do concurso atualizado para {concurso.Premio:C} (total ganho pelo bolão).";

                        if (conferencia.PossuiValoresIndefinidos)
                        {
                            mensagem += " Ainda há faixa premiada sem valor informado.";
                        }
                    }
                }

                TempData["Mensagem"] = mensagem;
            }

            return Redirect(Url.Action(nameof(Editar), new { id }) + "#premios-faixa");
        }

        // ------------------------------------------------------------------
        // Saldo em conta: saldos das carteiras usados no concurso
        // ------------------------------------------------------------------

        /// <summary>Participantes com saldo na carteira para usar neste concurso.</summary>
        [HttpGet]
        public IActionResult SaldosEmConta(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            return View(new SaldosEmContaViewModel
            {
                Concurso = concurso,
                Saldos = _carteiras.ListarSaldosParaConcurso(concurso.Id),
                Erro = ImpedimentoSaldosEmConta(concurso)
            });
        }

        /// <summary>
        /// Carrega no concurso todo o saldo disponível de cada participante
        /// (recalculado aqui, não vem do formulário). O saldo sai da carteira
        /// junto com a aposta. Carregar de novo acerta os valores pelos saldos atuais.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CarregarSaldosEmConta(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            var impedimento = ImpedimentoSaldosEmConta(concurso);

            if (impedimento != null)
            {
                TempData["Erro"] = impedimento;
                return RedirectToAction(nameof(SaldosEmConta), new { id });
            }

            var saldos = _carteiras.ListarSaldosParaConcurso(concurso.Id).Where(s => s.Disponivel > 0).ToList();

            if (saldos.Count == 0)
            {
                TempData["Erro"] = "Nenhum participante tem saldo na carteira.";
                return RedirectToAction(nameof(SaldosEmConta), new { id });
            }

            _concursos.DefinirSaldosEmConta(concurso.Id, saldos.ToDictionary(s => s.ParticipanteId, s => s.Disponivel));
            TempData["Mensagem"] = $"Saldo em conta de {saldos.Count} participante(s) carregado no concurso, total de {saldos.Sum(s => s.Disponivel):C}. " +
                "O valor saiu das carteiras junto com a aposta.";

            return Redirect(Url.Action(nameof(Editar), new { id }) + "#participantes");
        }

        /// <summary>Tira do concurso os saldos em conta, que voltam para as carteiras.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverSaldosEmConta(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            var impedimento = ImpedimentoSaldosEmConta(concurso);

            if (impedimento != null)
            {
                TempData["Erro"] = impedimento;
            }
            else
            {
                _concursos.DefinirSaldosEmConta(concurso.Id, new Dictionary<int, decimal>());
                TempData["Mensagem"] = $"Saldos em conta removidos do concurso: {concurso.TotalSaldoEmConta:C} voltaram para as carteiras.";
            }

            return RedirectToAction(nameof(SaldosEmConta), new { id });
        }

        /// <summary>
        /// Só concursos da carteira, ainda não encerrados, recebem saldos: nos
        /// anteriores o saldo não sairia da carteira; nos encerrados mudaria o rateio já feito.
        /// </summary>
        private static string ImpedimentoSaldosEmConta(Concurso concurso) =>
            !concurso.LancaNaCarteira
                ? "Este concurso é anterior à carteira: os saldos em conta não podem ser carregados nele."
                : concurso.Situacao == SituacaoConcurso.Encerrado
                    ? "O concurso está encerrado: os saldos em conta não podem mais mudar."
                    : null;

        /// <summary>Situação do pagamento do prêmio nas carteiras, para a tela do concurso.</summary>
        private void PreencherPagamentoPremio(ConcursoFormViewModel modelo, string concursoId)
        {
            modelo.PagamentoPremio = _carteiras.ObterPagamentoPremio(concursoId);

            if (modelo.Atual != null)
            {
                var conferencia = modelo.Conferencia ?? _servico.Conferir(modelo.Atual, OficialDe(modelo.Atual)).Conferencia;
                modelo.ImpedimentoPagamento = ConcursoService.ImpedimentoPagamentoPremio(modelo.Atual, conferencia);
                modelo.PagamentoExigeConfirmacao = ConcursoService.PagamentoExigeConfirmacao(conferencia);
            }
        }

        // ------------------------------------------------------------------
        // PIX do extrato bancário e participantes
        // ------------------------------------------------------------------

        /// <summary>Lê o extrato (OCR) e mostra os PIX recebidos para revisão.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanhoMaximoExtrato + 64 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = TamanhoMaximoExtrato + 64 * 1024)]
        public IActionResult LerExtrato(string id, IFormFile arquivo)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            if (arquivo == null || arquivo.Length == 0 || arquivo.Length > TamanhoMaximoExtrato)
            {
                TempData["Erro"] = "Selecione o PDF do extrato (até 15 MB).";
                return RedirectToAction(nameof(Editar), new { id });
            }

            ExtratoLido extrato;

            try
            {
                using var conteudo = arquivo.OpenReadStream();

                if (!EhPdf(conteudo))
                {
                    TempData["Erro"] = "O arquivo enviado não é um PDF.";
                    return RedirectToAction(nameof(Editar), new { id });
                }

                extrato = _leitorExtrato.Ler(conteudo);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Editar), new { id });
            }

            var recebidos = extrato.PixRecebidos.ToList();
            var jaImportados = _concursos.PixJaImportados(
                recebidos.Select(l => new PixParaImportar(l.DataHora, l.Documento, l.Historico, l.Nome, l.Nome, l.Valor)));

            var modelo = new RevisarPixViewModel
            {
                ConcursoId = concurso.Id,
                ConcursoTitulo = concurso.Titulo,
                Cliente = extrato.Cliente,
                Periodo = extrato.Periodo,
                OutrosLancamentos = extrato.Lancamentos.Count - recebidos.Count,
                LinhasNaoReconhecidas = extrato.LinhasNaoReconhecidas.ToList(),
                Linhas = recebidos
                    .Select(l =>
                    {
                        jaImportados.TryGetValue(PixParaImportar.ChavePix(l.DataHora, l.Documento, l.Valor), out var concursoImportado);
                        return new LinhaPixRevisao
                        {
                            DataHora = l.DataHora,
                            Documento = l.Documento,
                            Historico = l.Historico,
                            NomeExtrato = l.Nome,
                            Participante = l.Nome,
                            Valor = l.Valor,
                            SaldoConfere = l.SaldoConfere,
                            JaImportadoEm = concursoImportado,
                            Selecionado = concursoImportado == null
                        };
                    })
                    .OrderBy(l => l.DataHora)
                    .ToList()
            };

            return View("RevisarPix", modelo);
        }

        /// <summary>Importa os PIX marcados na revisão.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ImportarPix(RevisarPixViewModel modelo)
        {
            if (modelo == null || _concursos.Obter(modelo.ConcursoId) == null)
            {
                return NotFound();
            }

            var selecionados = (modelo.Linhas ?? new List<LinhaPixRevisao>())
                .Where(l => l.Selecionado && l.Valor > 0 && !string.IsNullOrWhiteSpace(l.Participante))
                .Select(l => new PixParaImportar(l.DataHora, l.Documento, l.Historico, l.NomeExtrato, l.Participante.Trim(), l.Valor))
                .ToList();

            if (selecionados.Count == 0)
            {
                TempData["Erro"] = "Nenhum PIX foi marcado para importação.";
                return RedirectToAction(nameof(Editar), new { id = modelo.ConcursoId });
            }

            var resultado = _concursos.ImportarPix(modelo.ConcursoId, selecionados);

            TempData["Mensagem"] = $"{resultado.Importados} PIX importado(s), total de {resultado.ValorImportado:C}, lançado(s) como entrada na carteira de cada participante."
                + (resultado.JaImportados > 0 ? $" {resultado.JaImportados} já estava(m) importado(s) e foi(ram) ignorado(s)." : string.Empty);

            return RedirectToAction(nameof(Editar), new { id = modelo.ConcursoId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExcluirPix(string id, long pixId)
        {
            _concursos.ExcluirPix(id, pixId);
            TempData["Mensagem"] = "PIX removido do concurso.";
            return RedirectToAction(nameof(Editar), new { id });
        }

        /// <summary>Inclui ou atualiza um participante (valor recebido fora do PIX).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SalvarParticipante(string id, string nome, decimal valorAvulso)
        {
            if (_concursos.Obter(id) == null)
            {
                return NotFound();
            }

            if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > 120)
            {
                TempData["Erro"] = "Informe o nome do participante (até 120 caracteres).";
            }
            else if (valorAvulso < 0)
            {
                TempData["Erro"] = "O valor não pode ser negativo.";
            }
            else
            {
                _concursos.SalvarParticipante(id, nome.Trim(), valorAvulso);
                TempData["Mensagem"] = $"Participante {nome.Trim()} salvo.";
            }

            return RedirectToAction(nameof(Editar), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverParticipante(string id, string nome)
        {
            _concursos.RemoverParticipante(id, nome);
            TempData["Mensagem"] = $"Participante {nome} removido do concurso.";
            return RedirectToAction(nameof(Editar), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanhoMaximoPdf + 64 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = TamanhoMaximoPdf + 64 * 1024)]
        public IActionResult EnviarComprovante(string id, IFormFile arquivo)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            if (arquivo == null || arquivo.Length == 0 || arquivo.Length > TamanhoMaximoPdf)
            {
                TempData["Erro"] = "Selecione um PDF de até 20 MB.";
                return RedirectToAction(nameof(Editar), new { id });
            }

            using var conteudo = new MemoryStream();
            arquivo.CopyTo(conteudo);
            conteudo.Position = 0;

            if (!EhPdf(conteudo))
            {
                TempData["Erro"] = "O arquivo enviado não é um PDF.";
                return RedirectToAction(nameof(Editar), new { id });
            }

            conteudo.Position = 0;
            ComprovanteLido lido;

            try
            {
                lido = _leitorComprovante.Ler(conteudo);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Editar), new { id });
            }

            var loteria = CatalogoLoterias.Obter(concurso.Loteria);

            if (lido.NumeroCompra != null && concurso.Comprovantes.Any(c => c.NumeroCompra == lido.NumeroCompra))
            {
                TempData["Erro"] = $"A compra nº {lido.NumeroCompra} já foi enviada neste concurso.";
                return RedirectToAction(nameof(Editar), new { id });
            }

            var daLoteria = lido.Apostas.Where(a => a.Loteria == concurso.Loteria).ToList();
            var efetivadas = daLoteria.Where(a => a.Efetivada).ToList();

            if (efetivadas.Count == 0)
            {
                TempData["Erro"] = daLoteria.Count > 0
                    ? $"Nenhuma aposta efetivada da {loteria.Nome} no PDF."
                    : $"O PDF não tem apostas da {loteria.Nome}.";
                return RedirectToAction(nameof(Editar), new { id });
            }

            List<string> jogos;
            try
            {
                jogos = ConcursoService.LerJogos(concurso.Loteria, string.Join(Environment.NewLine, efetivadas.Select(a => a.Texto)));
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning("Comprovante com jogo inválido: {Mensagem}", ex.Message);
                TempData["Erro"] = "O PDF foi lido, mas tem jogo fora das regras da modalidade: " + ex.Message;
                return RedirectToAction(nameof(Editar), new { id });
            }

            conteudo.Position = 0;
            var comprovante = _concursos.AdicionarComprovante(id, Path.GetFileName(arquivo.FileName), conteudo, lido.NumeroCompra, jogos);

            var mensagem = new StringBuilder($"Comprovante enviado: {jogos.Count} jogo(s) da {loteria.Nome} lido(s)");
            var concursosNoPdf = efetivadas.Where(a => a.Concurso.HasValue).Select(a => a.Concurso.Value).Distinct().ToList();
            mensagem.Append(concursosNoPdf.Count == 1 ? $", concurso {concursosNoPdf[0]}." : ".");

            if (concurso.NumeroConcurso.HasValue && concursosNoPdf.Count > 0 && !concursosNoPdf.Contains(concurso.NumeroConcurso.Value))
            {
                mensagem.Append($" Atenção: o PDF é do concurso {string.Join(", ", concursosNoPdf)}, e este bolão está com o nº {concurso.NumeroConcurso}.");
            }

            var naoEfetivadas = daLoteria.Count - efetivadas.Count;
            if (naoEfetivadas > 0)
            {
                mensagem.Append($" {naoEfetivadas} aposta(s) não efetivada(s) ficaram de fora.");
            }

            var outras = lido.Apostas.Count - daLoteria.Count;
            if (outras > 0)
            {
                mensagem.Append($" {outras} aposta(s) de outra modalidade ignorada(s).");
            }

            if (comprovante.JogosDaFilaPagos > 0)
            {
                mensagem.Append($" {comprovante.JogosDaFilaPagos} jogo(s) da fila marcado(s) como pago(s).");
            }

            TempData["Mensagem"] = mensagem.ToString();
            return RedirectToAction(nameof(Editar), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExcluirComprovante(string id, string arquivo)
        {
            _concursos.ExcluirComprovante(id, arquivo);

            TempData["Mensagem"] = "Comprovante e jogos lidos dele removidos.";
            return RedirectToAction(nameof(Editar), new { id });
        }

        /// <summary>Remove os jogos digitados antes de os jogos virem dos comprovantes.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverJogosSemComprovante(string id)
        {
            var removidos = _concursos.RemoverJogosSemComprovante(id);

            TempData["Mensagem"] = $"{removidos} jogo(s) sem comprovante removido(s).";
            return RedirectToAction(nameof(Editar), new { id });
        }

        // ------------------------------------------------------------------
        // Fila de jogos para pagamento (enviados pela geração de números)
        // ------------------------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverDaFila(string id, long jogoFilaId)
        {
            if (_concursos.RemoverDaFila(id, jogoFilaId))
            {
                TempData["Mensagem"] = "Jogo tirado da fila.";
            }
            else
            {
                TempData["Erro"] = "Jogo não encontrado na fila (jogos pagos não saem da fila).";
            }

            return Redirect(Url.Action(nameof(Editar), new { id }) + "#jogos-fila");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverNaoPagosDaFila(string id)
        {
            var removidos = _concursos.RemoverNaoPagosDaFila(id);

            TempData["Mensagem"] = $"{removidos} jogo(s) não pago(s) tirado(s) da fila.";
            return Redirect(Url.Action(nameof(Editar), new { id }) + "#jogos-fila");
        }

        // ------------------------------------------------------------------
        // Histórico de sorteios (base das estatísticas de geração)
        // ------------------------------------------------------------------

        [HttpGet]
        public IActionResult Historico([FromServices] SituacaoSincronizacao sincronizacao, TipoConcurso loteria = TipoConcurso.MegaSena)
        {
            if (!CatalogoLoterias.Existe(loteria))
            {
                return NotFound();
            }

            var modalidade = CatalogoLoterias.Obter(loteria);
            var ultima = sincronizacao.Ultima;

            return View(new HistoricoAdminViewModel
            {
                Loteria = modalidade,
                TotalConcursos = _historico.Contar(loteria),
                Recentes = _historico.ListarRecentes(loteria, 15),
                Situacao = modalidade.TemApi ? _historico.Situacao(loteria) : null,
                Proximo = modalidade.TemApi ? _resultadosOficiais.ListarProximos().FirstOrDefault(p => p.Loteria == loteria) : null,
                UltimaAtualizacao = ultima?.Quando,
                ResultadoAtualizacao = ultima?.Resultados.FirstOrDefault(r => r.Loteria.Tipo == loteria)
            });
        }

        /// <summary>Busca agora os resultados de todas as modalidades nas APIs (a mesma atualização automática).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AtualizarResultados([FromServices] SincronizadorResultados sincronizador, TipoConcurso loteria = TipoConcurso.MegaSena)
        {
            var resultados = await sincronizador.SincronizarAsync(HttpContext.RequestAborted);

            if (resultados == null)
            {
                TempData["Erro"] = "Uma atualização já está em andamento. Aguarde um instante e recarregue a página.";
                return RedirectToAction(nameof(Historico), new { loteria });
            }

            var cultura = CultureInfo.GetCultureInfo("pt-BR");
            var novidades = resultados
                .Where(r => r.Sucesso && (r.Novos > 0 || r.CargaCompleta))
                .Select(r => r.CargaCompleta
                    ? $"{r.Loteria.Nome}: histórico oficial carregado ({r.Ultimo.ToString("N0", cultura)} concursos)"
                    : $"{r.Loteria.Nome}: {r.Novos} concurso(s) novo(s), até o {r.Ultimo}")
                .ToList();

            TempData["Mensagem"] = novidades.Count > 0
                ? "Resultados atualizados. " + string.Join("; ", novidades) + "."
                : "Resultados conferidos: nenhum concurso novo.";

            var falhas = resultados.Where(r => !r.Sucesso).Select(r => $"{r.Loteria.Nome}: {r.Erro}").ToList();
            if (falhas.Count > 0)
            {
                TempData["Erro"] = "Não foi possível atualizar " + string.Join("; ", falhas) + ".";
            }

            return RedirectToAction(nameof(Historico), new { loteria });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AdicionarSorteio(HistoricoAdminViewModel modelo)
        {
            if (!CatalogoLoterias.Existe(modelo.TipoLoteria))
            {
                return NotFound();
            }

            var loteria = CatalogoLoterias.Obter(modelo.TipoLoteria);

            try
            {
                var extracoes = new List<int[]> { ConcursoService.LerSorteioOficial(loteria.Tipo, modelo.Dezenas) };

                if (loteria.ArquivosHistorico.Count > 1)
                {
                    extracoes.Add(ConcursoService.LerSorteioOficial(loteria.Tipo, modelo.DezenasSegundoSorteio));
                }

                var sequencia = _historico.Adicionar(loteria.Tipo, extracoes, modelo.NumeroConcurso, modelo.Data);
                TempData["Mensagem"] = $"Sorteio incluído no histórico da {loteria.Nome} (posição {sequencia}).";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Historico), new { loteria = loteria.Tipo });
        }

        /// <summary>Importa a planilha "todos os resultados" do site asloterias.com.br.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanhoMaximoExtrato + 64 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = TamanhoMaximoExtrato + 64 * 1024)]
        public IActionResult ImportarResultados(TipoConcurso loteria, IFormFile arquivo)
        {
            if (!CatalogoLoterias.Existe(loteria))
            {
                return NotFound();
            }

            if (arquivo == null || arquivo.Length == 0 || arquivo.Length > TamanhoMaximoExtrato)
            {
                TempData["Erro"] = "Selecione a planilha .xlsx de resultados (até 15 MB).";
                return RedirectToAction(nameof(Historico), new { loteria });
            }

            try
            {
                using var conteudo = arquivo.OpenReadStream();
                var resultados = PlanilhaResultadosReader.Ler(conteudo, loteria);
                var resumo = _historico.Importar(loteria, resultados);
                var nome = CatalogoLoterias.Obter(loteria).Nome;

                TempData["Mensagem"] = resumo.Substituiu
                    ? $"Histórico da {nome} substituído pelos resultados oficiais: {resultados.Count:N0} concursos (1 a {resumo.Ultimo})."
                    : $"Resultados da {nome} importados: {resumo.Inseridos:N0} novo(s), {resumo.Atualizados:N0} atualizado(s), até o concurso {resumo.Ultimo}.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Historico), new { loteria });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverUltimoSorteio(TipoConcurso loteria)
        {
            if (_historico.RemoverUltimo(loteria))
            {
                TempData["Mensagem"] = "Último sorteio removido do histórico.";
            }
            else
            {
                TempData["Erro"] = "O histórico desta loteria já está vazio.";
            }

            return RedirectToAction(nameof(Historico), new { loteria });
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// Valida o resultado para o histórico (regras do sorteio oficial).
        /// Erros vão para o ModelState e o concurso não é salvo.
        /// </summary>
        private int[] ValidarResultadoParaHistorico(ConcursoFormViewModel modelo)
        {
            var loteria = CatalogoLoterias.Obter(modelo.Loteria);

            if (loteria.ArquivosHistorico.Count > 1)
            {
                ModelState.AddModelError(nameof(modelo.IncluirNoHistorico),
                    $"A {loteria.Nome} tem dois sorteios por concurso: inclua os dois na tela Histórico de sorteios.");
                return null;
            }

            if (string.IsNullOrWhiteSpace(modelo.Resultado))
            {
                ModelState.AddModelError(nameof(modelo.Resultado), "Preencha o resultado para incluí-lo no histórico.");
                return null;
            }

            try
            {
                return ConcursoService.LerSorteioOficial(loteria.Tipo, modelo.Resultado);
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(modelo.Resultado), ex.Message);
                return null;
            }
        }

        /// <summary>Próximos concursos divulgados pela Caixa cujo sorteio ainda não passou.</summary>
        private IReadOnlyDictionary<TipoConcurso, ProximoConcurso> ProximosEmAberto()
        {
            var hoje = ProximoConcursoViewModel.HojeNoBrasil();
            return _resultadosOficiais.ListarProximos()
                .Where(p => ProximoConcursoViewModel.Criar(p, p.UltimoConcurso, hoje) != null)
                .ToDictionary(p => p.Loteria);
        }

        /// <summary>Resultado oficial (com o rateio) pelo nº do concurso; <c>null</c> sem número ou fora do histórico.</summary>
        private ConcursoOficial OficialDe(Concurso concurso) =>
            concurso.NumeroConcurso.HasValue ? _resultadosOficiais.ObterConcurso(concurso.Loteria, concurso.NumeroConcurso.Value) : null;

        private bool ResultadoJaNoHistorico(Concurso concurso)
        {
            if (string.IsNullOrWhiteSpace(concurso?.Resultado))
            {
                return false;
            }

            try
            {
                var dezenas = ConcursoService.LerSorteioOficial(concurso.Loteria, concurso.Resultado);
                return _historico.Contem(concurso.Loteria, concurso.NumeroConcurso, dezenas);
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>Compara em tempo constante para não vazar informação pela duração.</summary>
        private static bool SenhaConfere(string informada, string esperada) =>
            CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(informada ?? string.Empty)),
                SHA256.HashData(Encoding.UTF8.GetBytes(esperada ?? string.Empty)));

        private static bool EhPdf(Stream conteudo)
        {
            var cabecalho = new byte[5];
            var lidos = conteudo.Read(cabecalho, 0, cabecalho.Length);
            conteudo.Position = 0;
            return lidos == 5 && Encoding.ASCII.GetString(cabecalho) == "%PDF-";
        }
    }
}
