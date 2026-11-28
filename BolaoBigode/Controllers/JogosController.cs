using BolaoBigode.Data;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Geracao;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Controllers
{
    /// <summary>Geração de jogos das loterias (somente administrador).</summary>
    [Authorize]
    public class JogosController : Controller
    {
        private const string MensagemEntradaInvalida =
            "Não foi possível interpretar os campos informados. Use apenas números inteiros separados por vírgula.";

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
                Processado = parametros.Processar,
                Concursos = _concursos.Listar()
                    .Where(c => c.Loteria == parametros.TipoConcurso && c.Situacao != Domain.Bolao.SituacaoConcurso.Encerrado)
                    .ToList()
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
