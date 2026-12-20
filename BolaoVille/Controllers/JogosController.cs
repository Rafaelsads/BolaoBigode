using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Geracao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Controllers
{
    /// <summary>Geração de jogos das loterias (somente administrador).</summary>
    [Authorize]
    public class JogosController : Controller
    {
        private const string MensagemEntradaInvalida =
            "Não foi possível interpretar os campos informados. Use apenas números inteiros separados por vírgula.";

        /// <summary>Jogos aceitos por envio à fila (o mesmo máximo da geração).</summary>
        private const int MaximoJogosPorEnvio = 5000;

        private readonly GeradorJogos _gerador;
        private readonly GeradorJogoDosAnimais _geradorAnimais;
        private readonly IConcursoRepository _concursos;
        private readonly ILogger<JogosController> _logger;

        public JogosController(
            GeradorJogos gerador,
            GeradorJogoDosAnimais geradorAnimais,
            IConcursoRepository concursos,
            ILogger<JogosController> logger)
        {
            _gerador = gerador;
            _geradorAnimais = geradorAnimais;
            _concursos = concursos;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Gerar(JogoParametrosViewModel parametros)
        {
            parametros ??= new JogoParametrosViewModel();

            if (parametros.TipoConcurso == TipoConcurso.JogoDosAnimais)
            {
                return RedirectToAction(nameof(Animais));
            }

            var tipoInvalido = ModelState.TryGetValue(nameof(parametros.TipoConcurso), out var tipoInformado)
                && tipoInformado.Errors.Count > 0;

            if (tipoInvalido || !CatalogoLoterias.Existe(parametros.TipoConcurso))
            {
                return NotFound();
            }

            var modelo = new JogoViewModel
            {
                Loteria = CatalogoLoterias.Obter(parametros.TipoConcurso),
                Parametros = parametros,
                Processado = parametros.Processar
            };

            if (ModelState.IsValid)
            {
                // Ao abrir a tela pelo menu, calcula só as estatísticas do
                // histórico (sem jogos); os jogos são gerados ao processar.
                var configuracao = parametros.ParaJogosCaixa();
                if (!parametros.Processar)
                {
                    configuracao.TotalJogosEnviar = 0;
                }

                Executar(() => modelo.Jogo = _gerador.Gerar(configuracao), parametros.TipoConcurso);
            }

            var gerados = modelo.Jogo.JogosDaSorte.Count;
            var mostrarGerados = parametros.Processar && ModelState.IsValid && gerados > 0;

            if (gerados > 0)
            {
                modelo.ConcursosEmAberto = _concursos.ListarEmAberto(parametros.TipoConcurso);
            }

            modelo.Abas = new[]
            {
                new AbaNav("parametros", "Gerar números", "bi-sliders", ativa: !mostrarGerados),
                new AbaNav("gerados", "Números gerados", "bi-grid-3x3-gap", ativa: mostrarGerados,
                    contador: gerados > 0 ? gerados.ToString() : null),
                new AbaNav("script", "Script da Caixa", "bi-code-slash"),
                new AbaNav("estatisticas", "Histórico e estatísticas", "bi-graph-up")
            };

            return View(modelo);
        }

        /// <summary>
        /// Põe os jogos gerados na fila para pagamento de um concurso em aberto
        /// da mesma modalidade. Ficam "não pagos" até virem num comprovante.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EnviarAoConcurso(string concursoId, TipoConcurso tipoConcurso, string jogos)
        {
            var concurso = string.IsNullOrWhiteSpace(concursoId) ? null : _concursos.Obter(concursoId);

            if (concurso == null)
            {
                return NotFound();
            }

            var loteria = CatalogoLoterias.Obter(concurso.Loteria);

            if (concurso.Loteria != tipoConcurso)
            {
                TempData["Erro"] = $"O concurso {concurso.Titulo} é da {loteria.Nome}; os jogos não foram enviados.";
                return RedirectToAction("Editar", "Admin", new { id = concurso.Id });
            }

            if (concurso.Situacao == SituacaoConcurso.Encerrado)
            {
                TempData["Erro"] = $"O concurso {concurso.Titulo} está encerrado; os jogos não foram enviados.";
                return RedirectToAction("Editar", "Admin", new { id = concurso.Id });
            }

            List<string> lidos;
            try
            {
                lidos = ConcursoService.LerJogos(concurso.Loteria, jogos ?? string.Empty);
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning("Jogos inválidos enviados à fila: {Mensagem}", ex.Message);
                TempData["Erro"] = "Os jogos não foram enviados: " + ex.Message;
                return RedirectToAction("Editar", "Admin", new { id = concurso.Id });
            }

            if (lidos.Count == 0 || lidos.Count > MaximoJogosPorEnvio)
            {
                TempData["Erro"] = lidos.Count == 0
                    ? "Nenhum jogo para enviar. Gere os números e envie de novo."
                    : $"Envie no máximo {MaximoJogosPorEnvio} jogos de uma vez.";
                return RedirectToAction("Editar", "Admin", new { id = concurso.Id });
            }

            var resultado = _concursos.AdicionarNaFila(concurso.Id, lidos);

            var mensagem = resultado.Adicionados > 0
                ? $"{resultado.Adicionados} jogo(s) da {loteria.Nome} enviado(s) para a fila de pagamento de {concurso.Titulo}."
                : $"Nenhum jogo novo: os jogos já estavam na fila de pagamento de {concurso.Titulo}.";
            if (resultado.Adicionados > 0 && resultado.JaNaFila > 0)
            {
                mensagem += $" {resultado.JaNaFila} jogo(s) já estavam na fila e foram ignorados.";
            }
            if (resultado.JaPagos > 0)
            {
                mensagem += $" {resultado.JaPagos} já constam em comprovante e entraram como pagos.";
            }

            TempData["Mensagem"] = mensagem;
            return RedirectToAction(nameof(AdminController.Editar), "Admin", new { id = concurso.Id }, "jogos-fila");
        }

        [HttpGet]
        public IActionResult Animais(JogoParametrosViewModel parametros)
        {
            parametros ??= new JogoParametrosViewModel();
            parametros.TipoConcurso = TipoConcurso.JogoDosAnimais;

            var modelo = new JogoAnimaisViewModel
            {
                Titulo = CatalogoLoterias.Obter(TipoConcurso.JogoDosAnimais).Nome,
                Parametros = parametros
            };

            if (ModelState.IsValid)
            {
                Executar(() => modelo.Resultado = _geradorAnimais.Gerar(parametros.ParaJogosCaixa()), TipoConcurso.JogoDosAnimais);
            }

            var gerados = modelo.Milhares.Count;
            var historico = modelo.Resultado.MilharHistorico.Count;
            var mostrarGerados = parametros.Processar && ModelState.IsValid && gerados > 0;

            modelo.Abas = new[]
            {
                new AbaNav("parametros", "Gerar números", "bi-sliders", ativa: !mostrarGerados),
                new AbaNav("gerados", "Números gerados", "bi-grid-3x3-gap", ativa: mostrarGerados,
                    contador: gerados > 0 ? gerados.ToString() : null),
                new AbaNav("historico", "Histórico", "bi-clock-history",
                    contador: historico > 0 ? historico.ToString() : null)
            };

            return View(modelo);
        }

        /// <summary>
        /// Executa a geração convertendo exceções de regra de negócio e de
        /// formato em mensagens de validação para o usuário.
        /// </summary>
        private void Executar(Action acao, TipoConcurso tipo)
        {
            try
            {
                acao();
            }
            catch (InvalidOperationException ex)
            {
                // Mensagens de regra de negócio são escritas para o usuário final.
                _logger.LogWarning(ex, "Regra de negócio impediu a geração de jogos para {TipoConcurso}", tipo);
                ModelState.AddModelError(string.Empty, ex.Message);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
            {
                _logger.LogWarning(ex, "Entrada inválida ao gerar jogos para {TipoConcurso}", tipo);
                ModelState.AddModelError(string.Empty, MensagemEntradaInvalida);
            }
        }
    }
}
