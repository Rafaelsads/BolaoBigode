using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Auditoria;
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
        private readonly decimal _limiteAporte;
        private readonly ILogger<AdminController> _logger;
        private readonly IAlteracaoRepository _alteracoes;
        private readonly IOrigemAlteracao _origem;

        public AdminController(
            IConcursoRepository concursos,
            ICarteiraRepository carteiras,
            IHistoricoSorteiosAdmin historico,
            ILeitorExtrato leitorExtrato,
            ILeitorComprovante leitorComprovante,
            IResultadosOficiais resultadosOficiais,
            ConcursoService servico,
            IOptions<AdminOptions> admin,
            IOptions<BolaoOptions> bolao,
            ILogger<AdminController> logger,
            IAlteracaoRepository alteracoes,
            IOrigemAlteracao origem)
        {
            _alteracoes = alteracoes;
            _origem = origem;
            _concursos = concursos;
            _carteiras = carteiras;
            _historico = historico;
            _leitorExtrato = leitorExtrato;
            _leitorComprovante = leitorComprovante;
            _resultadosOficiais = resultadosOficiais;
            _servico = servico;
            _admin = admin.Value;
            _limiteAporte = bolao.Value.LimiteAportePorConcurso;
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

            return Url.IsLocalUrl(modelo.ReturnUrl) ? LocalRedirect(modelo.ReturnUrl) : RedirectToAction(nameof(Index));
        }

        /// <summary>"3 tentativas com senha incorreta desde a última entrada (a mais recente em 19/12/2026 08:30, do IP 1.2.3.4)."</summary>
        public static string AvisoSenhasIncorretas(IReadOnlyList<RegistroAlteracao> recusadas)
        {
            var ultima = recusadas[0];
            var quando = ultima.RegistradoEm.AddHours(-3).ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR"));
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

        // ------------------------------------------------------------------
        // Concursos
        // ------------------------------------------------------------------

        public IActionResult Index()
        {
            var concursos = _concursos.Listar();
            return View(new AdminIndexViewModel { Concursos = concursos, Pendencias = MontarPendencias(concursos) });
        }

        /// <summary>
        /// Painel "O que falta fazer": avisos dos concursos em andamento e dos
        /// encerrados que usam a carteira. Os resultados da Caixa vêm numa
        /// consulta por modalidade, e os créditos das carteiras numa só.
        /// </summary>
        private IReadOnlyList<PendenciasConcurso> MontarPendencias(IReadOnlyList<Concurso> concursos)
        {
            var avaliados = concursos.Where(Pendencias.Avalia).ToList();

            if (avaliados.Count == 0)
            {
                return Array.Empty<PendenciasConcurso>();
            }

            var oficiais = _resultadosOficiais.ObterDosConcursos(avaliados);
            var creditos = _carteiras.ObterCreditosDosConcursos();
            var hoje = ProximoConcursoViewModel.HojeNoBrasil();

            return avaliados
                .Select(c =>
                {
                    var oficial = oficiais.GetValueOrDefault(c.Id);
                    var premioPago = creditos.PremioPago.Contains(c.Id);

                    // A conferência só serve para o aviso do prêmio ganho e ainda não lançado.
                    var conferencia = c.Situacao == SituacaoConcurso.Encerrado && !premioPago ? _servico.Conferir(c, oficial).Conferencia : null;
                    var contexto = new ContextoPendencias(oficial, conferencia, premioPago,
                        creditos.ReservaDistribuida.Contains(c.Id), hoje, _limiteAporte);
                    return new PendenciasConcurso(c, Pendencias.Listar(c, contexto));
                })
                .Where(p => p.Itens.Count > 0)
                .ToList();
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
                return ReexibirFormulario(modelo, concurso);
            }

            if (modelo.Novo)
            {
                concurso.Id = ConcursoService.CriarId(modelo.Titulo, _concursos.ListarIds());
            }

            modelo.AplicarEm(concurso);

            try
            {
                _concursos.Salvar(concurso);
            }
            catch (InvalidOperationException ex)
            {
                // Prêmio já pago nas carteiras: valores, percentuais e situação estão travados.
                ModelState.AddModelError(string.Empty, ex.Message);
                return ReexibirFormulario(modelo, _concursos.Obter(modelo.Id) ?? concurso);
            }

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

        /// <summary>Mostra de novo o formulário com os erros (dados digitados mantidos).</summary>
        private IActionResult ReexibirFormulario(ConcursoFormViewModel modelo, Concurso concurso)
        {
            modelo.Atual = modelo.Novo ? null : concurso;
            modelo.ResultadoNoHistorico = !modelo.Novo && ResultadoJaNoHistorico(concurso);
            modelo.Proximos = modelo.Novo ? ProximosEmAberto() : modelo.Proximos;

            if (!modelo.Novo)
            {
                PreencherPagamentoPremio(modelo, concurso.Id);
            }

            return View("Editar", modelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Excluir(string id)
        {
            try
            {
                _concursos.Excluir(id);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Editar), new { id });
            }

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

                try
                {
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
                catch (InvalidOperationException ex)
                {
                    TempData["Erro"] = ex.Message;
                }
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
                Erro = ImpedimentoSaldosEmConta(concurso),
                LimiteAporte = _limiteAporte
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

            try
            {
                _concursos.DefinirSaldosEmConta(concurso.Id, saldos.ToDictionary(s => s.ParticipanteId, s => s.Disponivel));
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(SaldosEmConta), new { id });
            }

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
                try
                {
                    _concursos.DefinirSaldosEmConta(concurso.Id, new Dictionary<int, decimal>());
                    TempData["Mensagem"] = $"Saldos em conta removidos do concurso: {concurso.TotalSaldoEmConta:C} voltaram para as carteiras.";
                }
                catch (InvalidOperationException ex)
                {
                    TempData["Erro"] = ex.Message;
                }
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

        /// <summary>Situação do pagamento do prêmio e do fundo de reserva nas carteiras, para a tela do concurso.</summary>
        private void PreencherPagamentoPremio(ConcursoFormViewModel modelo, string concursoId)
        {
            modelo.PagamentoPremio = _carteiras.ObterPagamentoPremio(concursoId);
            modelo.DistribuicaoReserva = _carteiras.ObterDistribuicaoReserva(concursoId);

            if (modelo.Atual != null)
            {
                var conferencia = modelo.Conferencia ?? _servico.Conferir(modelo.Atual, OficialDe(modelo.Atual)).Conferencia;
                modelo.ImpedimentoPagamento = ConcursoService.ImpedimentoPagamentoPremio(modelo.Atual, conferencia);
                modelo.PagamentoExigeConfirmacao = ConcursoService.PagamentoExigeConfirmacao(conferencia);
                modelo.ImpedimentoReserva = ConcursoService.ImpedimentoDistribuicaoReserva(
                    modelo.Atual, modelo.PagamentoPremio != null, ProximoConcursoViewModel.HojeNoBrasil());
            }
        }

        // ------------------------------------------------------------------
        // PIX do extrato bancário e participantes
        // ------------------------------------------------------------------

        /// <summary>
        /// Lê o extrato e mostra os PIX recebidos para revisão: PDF (por OCR), OFX
        /// ou CSV (texto pronto, com o nome inteiro do pagador).
        /// </summary>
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
                TempData["Erro"] = "Selecione o extrato em PDF, OFX ou CSV (até 15 MB).";
                return RedirectToAction(nameof(Editar), new { id });
            }

            if (_carteiras.ObterPagamentoPremio(concurso.Id) != null)
            {
                TempData["Erro"] = $"O prêmio de {concurso.Titulo} já foi lançado nas carteiras, então os PIX dele não mudam mais. " +
                    "Importe os PIX novos no concurso seguinte.";
                return RedirectToAction(nameof(Editar), new { id });
            }

            ExtratoLido extrato;

            try
            {
                using var conteudo = new MemoryStream();
                using (var enviado = arquivo.OpenReadStream())
                {
                    enviado.CopyTo(conteudo);
                }

                var bytes = conteudo.ToArray();
                var formato = ExtratoArquivoParser.Detectar(bytes.Take(4096).ToArray(), arquivo.FileName);

                switch (formato)
                {
                    case FormatoExtrato.Pdf:
                        conteudo.Position = 0;
                        extrato = _leitorExtrato.Ler(conteudo);
                        break;
                    case FormatoExtrato.Ofx:
                        extrato = ExtratoArquivoParser.InterpretarOfx(ExtratoArquivoParser.LerTexto(bytes));
                        break;
                    case FormatoExtrato.Csv:
                        extrato = ExtratoArquivoParser.InterpretarCsv(ExtratoArquivoParser.LerTexto(bytes));
                        break;
                    default:
                        TempData["Erro"] = "O arquivo enviado não é um extrato em PDF, OFX ou CSV.";
                        return RedirectToAction(nameof(Editar), new { id });
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Editar), new { id });
            }

            var recebidos = extrato.PixRecebidos.OrderBy(l => l.DataHora).ToList();
            var modelo = new RevisarPixViewModel
            {
                ConcursoId = concurso.Id,
                Cliente = extrato.Cliente,
                Periodo = extrato.Periodo,
                OutrosLancamentos = extrato.Lancamentos.Count - recebidos.Count,
                LinhasNaoReconhecidas = extrato.LinhasNaoReconhecidas.ToList(),
                Linhas = recebidos
                    .Select(l => new LinhaPixRevisao
                    {
                        DataHora = l.DataHora,
                        Documento = l.Documento,
                        Historico = l.Historico,
                        NomeExtrato = l.Nome,
                        Participante = l.Nome,
                        Valor = l.Valor,
                        SaldoConfere = l.SaldoConfere
                    })
                    .ToList()
            };

            // Já vem com o participante cadastrado (evita criar "Ana Exemplo da Sil" ao lado de "Ana Exemplo da Silva").
            var reconhecidos = _concursos.ReconhecerParticipantes(modelo.Linhas.Select(l => l.NomeExtrato));
            foreach (var linha in modelo.Linhas)
            {
                if (linha.NomeExtrato != null && reconhecidos.GetValueOrDefault(linha.NomeExtrato) is string existente)
                {
                    linha.Participante = existente;
                }
            }

            PrepararRevisao(modelo, concurso, marcarNovos: true);
            return View("RevisarPix", modelo);
        }

        /// <summary>
        /// Importa os PIX marcados na revisão. Com algum PIX marcado com valor ou
        /// nome inválido, nada é importado e a revisão volta com o problema apontado.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ImportarPix(RevisarPixViewModel modelo)
        {
            var concurso = string.IsNullOrWhiteSpace(modelo?.ConcursoId) ? null : _concursos.Obter(modelo.ConcursoId);

            if (concurso == null)
            {
                return NotFound();
            }

            modelo.Linhas ??= new List<LinhaPixRevisao>();

            for (var i = 0; i < modelo.Linhas.Count; i++)
            {
                if (modelo.Linhas[i].Selecionado)
                {
                    modelo.Linhas[i].Problema = ProblemaNaLinhaPix(modelo.Linhas[i], i);
                }
            }

            var selecionados = modelo.Linhas.Where(l => l.Selecionado).ToList();

            if (selecionados.Count == 0)
            {
                TempData["Erro"] = "Nenhum PIX foi marcado para importação.";
                return RedirectToAction(nameof(Editar), new { id = concurso.Id });
            }

            var comProblema = selecionados.Count(l => l.Problema != null);

            if (comProblema > 0)
            {
                modelo.Erro = $"{comProblema} PIX marcado(s) com problema. Nada foi importado: corrija ou desmarque e importe de novo.";
                PrepararRevisao(modelo, concurso, marcarNovos: false);
                return View("RevisarPix", modelo);
            }

            try
            {
                var resultado = _concursos.ImportarPix(concurso.Id, selecionados
                    .Select(l => new PixParaImportar(l.DataHora, l.Documento, l.Historico, l.NomeExtrato, l.Participante.Trim(), l.Valor))
                    .ToList());

                TempData["Mensagem"] = $"{resultado.Importados} PIX importado(s), total de {resultado.ValorImportado:C}, lançado(s) como entrada na carteira de cada participante."
                    + (resultado.JaImportados > 0 ? $" {resultado.JaImportados} já estava(m) importado(s) e foi(ram) ignorado(s)." : string.Empty);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Editar), new { id = concurso.Id });
        }

        /// <summary>
        /// Concurso de destino, PIX já importados e participantes novos da
        /// revisão. Com <paramref name="marcarNovos"/>, marca para importar os
        /// ainda não importados; senão, mantém a marcação feita pelo administrador.
        /// </summary>
        private void PrepararRevisao(RevisarPixViewModel modelo, Concurso concurso, bool marcarNovos)
        {
            modelo.ConcursoId = concurso.Id;
            modelo.ConcursoTitulo = concurso.Titulo;

            var linhas = modelo.Linhas;
            var jaImportados = _concursos.PixJaImportados(linhas
                .Select(l => new PixParaImportar(l.DataHora, l.Documento, l.Historico, l.NomeExtrato, l.Participante, l.Valor))
                .ToList());
            var cadastrados = _concursos.NomesCadastrados(linhas.Select(l => l.Participante));

            for (var i = 0; i < linhas.Count; i++)
            {
                var linha = linhas[i];
                linha.JaImportadoEm = jaImportados[i];
                linha.Selecionado = jaImportados[i] == null && (marcarNovos || linha.Selecionado);
                linha.ParticipanteNovo = !string.IsNullOrWhiteSpace(linha.Participante)
                    && !cadastrados.Contains(ConcursoRepository.NormalizarNome(linha.Participante));
            }

            modelo.LimiteAporte = _limiteAporte;
            modelo.AcimaDoLimite = AcimaDoLimiteNaRevisao(linhas, concurso);
        }

        /// <summary>
        /// Participantes que, com os PIX marcados, passam do limite de aporte no
        /// concurso (cláusula 3): a cota de hoje no concurso mais os PIX marcados
        /// com o mesmo nome. Só avisa, a importação continua permitida. Cada linha
        /// desses participantes guarda o total com que ele fica.
        /// </summary>
        private List<ParticipanteAcimaDoLimite> AcimaDoLimiteNaRevisao(List<LinhaPixRevisao> linhas, Concurso concurso)
        {
            var marcadas = linhas
                .Where(l => l.Selecionado && l.Valor > 0 && !string.IsNullOrWhiteSpace(l.Participante))
                .GroupBy(l => ConcursoRepository.NormalizarNome(l.Participante))
                .ToList();

            if (_limiteAporte <= 0 || marcadas.Count == 0)
            {
                return new List<ParticipanteAcimaDoLimite>();
            }

            var cotas = concurso.Participantes
                .Where(p => !string.IsNullOrWhiteSpace(p.Nome))
                .GroupBy(p => ConcursoRepository.NormalizarNome(p.Nome))
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Cota));
            var administradores = _concursos.NomesDeAdministradores(marcadas.Select(g => g.First().Participante));
            var acima = new List<ParticipanteAcimaDoLimite>();

            foreach (var grupo in marcadas)
            {
                var total = cotas.GetValueOrDefault(grupo.Key) + grupo.Sum(l => l.Valor);

                if (LimiteAporte.Excedente(total, _limiteAporte, administradores.Contains(grupo.Key)) > 0)
                {
                    foreach (var linha in grupo)
                    {
                        linha.TotalNoConcurso = total;
                    }

                    acima.Add(new ParticipanteAcimaDoLimite(grupo.First().Participante.Trim(), total));
                }
            }

            return acima.OrderBy(a => a.Nome, StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), true)).ToList();
        }

        /// <summary>Problema que impede importar a linha marcada; <c>null</c> quando está certa.</summary>
        private string ProblemaNaLinhaPix(LinhaPixRevisao linha, int indice)
        {
            var prefixo = $"{nameof(RevisarPixViewModel.Linhas)}[{indice}].";

            if (ModelState.TryGetValue(prefixo + nameof(LinhaPixRevisao.Valor), out var valor) && valor.Errors.Count > 0)
            {
                return valor.Errors[0].ErrorMessage;
            }

            if (ModelState.Any(e => e.Key.StartsWith(prefixo, StringComparison.Ordinal) && e.Value.Errors.Count > 0)
                || string.IsNullOrWhiteSpace(linha.Documento) || linha.DataHora == default)
            {
                return "Dados da linha do extrato incompletos. Leia o extrato de novo.";
            }

            if (linha.Valor <= 0)
            {
                return "Informe um valor maior que zero (ou desmarque o PIX).";
            }

            if (linha.Valor > ValorDigitado.ValorMaximo)
            {
                return $"O valor passa do limite de {ValorDigitado.ValorMaximo:C}.";
            }

            if (string.IsNullOrWhiteSpace(linha.Participante) || linha.Participante.Trim().Length > 120)
            {
                return "Informe o nome do participante (até 120 caracteres).";
            }

            return null;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExcluirPix(string id, long pixId)
        {
            try
            {
                _concursos.ExcluirPix(id, pixId);
                TempData["Mensagem"] = "PIX removido do concurso.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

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
            else if (ModelState.TryGetValue(nameof(valorAvulso), out var lido) && lido.Errors.Count > 0)
            {
                // Sem isto, um valor digitado errado viraria zero e apagaria o valor avulso.
                TempData["Erro"] = $"Valor de {nome.Trim()} não foi salvo: {lido.Errors[0].ErrorMessage}";
            }
            else if (valorAvulso < 0 || valorAvulso > ValorDigitado.ValorMaximo)
            {
                TempData["Erro"] = $"Informe um valor entre zero e {ValorDigitado.ValorMaximo:C}.";
            }
            else
            {
                try
                {
                    _concursos.SalvarParticipante(id, nome.Trim(), valorAvulso);
                    TempData["Mensagem"] = $"Participante {nome.Trim()} salvo.";
                }
                catch (InvalidOperationException ex)
                {
                    TempData["Erro"] = ex.Message;
                }
            }

            return Redirect(Url.Action(nameof(Editar), new { id }) + "#participantes");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverParticipante(string id, string nome)
        {
            try
            {
                _concursos.RemoverParticipante(id, nome);
                TempData["Mensagem"] = $"Participante {nome} removido do concurso.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return Redirect(Url.Action(nameof(Editar), new { id }) + "#participantes");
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
            Comprovante comprovante;

            try
            {
                // Recusa a mesma compra (ou o mesmo arquivo) de novo: os jogos contariam em dobro.
                comprovante = _concursos.AdicionarComprovante(id, arquivo.FileName, conteudo, lido.NumeroCompra, jogos);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Editar), new { id });
            }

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
