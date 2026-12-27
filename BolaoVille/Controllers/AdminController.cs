using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Controllers
{
    /// <summary>
    /// Administração dos concursos: lista com o que falta fazer, cadastro,
    /// edição, exclusão e prêmios por faixa. As outras partes da tela do
    /// concurso ficam em <see cref="ParticipantesDoConcursoController"/>,
    /// <see cref="JogosDoConcursoController"/> e <see cref="CarteirasController"/>.
    /// </summary>
    [Authorize]
    public class AdminController : Controller
    {
        private readonly IConcursoRepository _concursos;
        private readonly ICarteiraRepository _carteiras;
        private readonly IHistoricoSorteiosAdmin _historico;
        private readonly IResultadosOficiais _resultadosOficiais;
        private readonly ConcursoService _servico;
        private readonly decimal _limiteAporte;

        public AdminController(
            IConcursoRepository concursos,
            ICarteiraRepository carteiras,
            IHistoricoSorteiosAdmin historico,
            IResultadosOficiais resultadosOficiais,
            ConcursoService servico,
            IOptions<BolaoOptions> bolao)
        {
            _concursos = concursos;
            _carteiras = carteiras;
            _historico = historico;
            _resultadosOficiais = resultadosOficiais;
            _servico = servico;
            _limiteAporte = bolao.Value.LimiteAportePorConcurso;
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
            var hoje = Brasil.Hoje();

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

            // Valores que ainda existem no enum só para ler dados antigos (Jogo dos Animais) não são aceitos.
            if (!CatalogoLoterias.Existe(modelo.Loteria))
            {
                ModelState.AddModelError(nameof(modelo.Loteria), "Escolha uma modalidade da lista.");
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
                ? "Concurso criado. Agora vincule os participantes (com o saldo da carteira) e envie os comprovantes."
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

            var faixas = CatalogoLoterias.ObterOuNulo(concurso.Loteria)?.FaixasPremiadas ?? Array.Empty<int>();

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

            return RedirectToAction(nameof(Editar), null, new { id }, "premios-faixa");
        }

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
                    modelo.Atual, modelo.PagamentoPremio != null, Brasil.Hoje());
            }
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
            var hoje = Brasil.Hoje();
            return _resultadosOficiais.ListarProximos()
                .Where(p => ProximoConcursoViewModel.Criar(p, p.UltimoConcurso, hoje) != null)
                .ToDictionary(p => p.Loteria);
        }

        /// <summary>Resultado oficial (com o rateio) pelo nº do concurso; <c>null</c> sem número ou fora do histórico.</summary>
        private ConcursoOficial OficialDe(Concurso concurso) => _resultadosOficiais.ObterDoConcurso(concurso);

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
    }
}
