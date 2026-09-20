using BolaoBigode.Models;
using BolaoBigode.Models.Enuns;
using BolaoBigode.Models.Repository;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace BolaoBigode.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        /// <summary>
        /// Mensagem exibida quando o texto informado não segue o padrão esperado.
        /// Evita vazar mensagens técnicas (ex.: FormatException) para o usuário.
        /// </summary>
        private const string MensagemEntradaInvalida =
            "Não foi possível interpretar os campos informados. Use apenas números inteiros separados por vírgula.";

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        /// <summary>Painel inicial com indicadores e saldo dos participantes.</summary>
        public IActionResult Index()
        {
            return View(DashboardDemonstracao.Criar());
        }

        // ------------------------------------------------------------------
        // Geração de jogos das loterias da Caixa
        // ------------------------------------------------------------------

        [HttpGet]
        public IActionResult JogoBase(JogoParametrosViewModel parametros)
        {
            parametros ??= new JogoParametrosViewModel();

            var modelo = new JogoViewModel { Parametros = parametros, Jogo = new JogosCaixa() };

            try
            {
                var negocio = new BolaoBigodeBusinessObject(parametros.ParaJogosCaixa());
                modelo.Jogo = negocio.JogosCaixa as JogosCaixa ?? new JogosCaixa();
                modelo.Titulo = negocio.TituloPagina;
            }
            catch (InvalidOperationException ex)
            {
                // Regra de negócio não atendida (ex.: dezenas excluídas demais).
                // A mensagem da exceção é escrita para o usuário final, então
                // pode ser exibida diretamente.
                _logger.LogWarning(ex, "Regra de negócio impediu a geração de jogos para {TipoConcurso}", parametros.TipoConcurso);
                ModelState.AddModelError(string.Empty, ex.Message);
                modelo.Titulo = NomeLoteca(parametros.TipoConcurso);
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                _logger.LogWarning(ex, "Entrada inválida ao gerar jogos para {TipoConcurso}", parametros.TipoConcurso);
                ModelState.AddModelError(string.Empty, MensagemEntradaInvalida);
                modelo.Titulo = NomeLoteca(parametros.TipoConcurso);
            }

            modelo.Titulo ??= NomeLoteca(parametros.TipoConcurso);
            modelo.Subtitulo = DescreverLoteca(parametros.TipoConcurso, modelo.Jogo);
            modelo.Abas = AbasJogoBase(modelo.Jogo);

            return View(modelo);
        }

        [HttpGet]
        public IActionResult JogoDosAnimais(JogoParametrosViewModel parametros)
        {
            parametros ??= new JogoParametrosViewModel();
            parametros.TipoConcurso = TipoConcurso.JogoDosAnimais;

            var modelo = new JogoAnimaisViewModel { Parametros = parametros };

            try
            {
                var negocio = new JogoAnimaisBigodeBusinessObject(parametros.ParaJogosCaixa());
                modelo.Animais = negocio;
                modelo.Titulo = negocio.TituloPagina;
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Regra de negócio impediu a geração dos jogos do Jogo dos Animais");
                ModelState.AddModelError(string.Empty, ex.Message);
                modelo.Animais = new JogoAnimaisBigodeBusinessObject(new JogoDosAnimais(parametros.ParaJogosCaixa()));
                modelo.Titulo = NomeLoteca(TipoConcurso.JogoDosAnimais);
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                _logger.LogWarning(ex, "Entrada inválida ao gerar os jogos do Jogo dos Animais");
                ModelState.AddModelError(string.Empty, MensagemEntradaInvalida);
                modelo.Animais = new JogoAnimaisBigodeBusinessObject(new JogoDosAnimais(parametros.ParaJogosCaixa()));
                modelo.Titulo = NomeLoteca(TipoConcurso.JogoDosAnimais);
            }

            modelo.Titulo ??= NomeLoteca(TipoConcurso.JogoDosAnimais);
            modelo.Subtitulo = "Apostas de 4 dígitos no Jogo dos Animais.";
            modelo.Abas = AbasJogoAnimais(modelo.Animais);

            return View(modelo);
        }

        // ------------------------------------------------------------------
        // Conferência de resultado
        // ------------------------------------------------------------------

        [HttpGet]
        public IActionResult ConfResultado()
        {
            return View(new ConferirResultadoViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ConfResultadoConfirm(ConferirResultadoViewModel modelo)
        {
            modelo ??= new ConferirResultadoViewModel();

            if (!ModelState.IsValid)
            {
                return View("ConfResultado", modelo);
            }

            try
            {
                modelo.Conferencia = new ConfResultado(
                    modelo.Resultado,
                    NormalizarJogos(modelo.Jogos),
                    modelo.Premio);
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                _logger.LogWarning(ex, "Falha ao conferir os jogos informados");
                ModelState.AddModelError(string.Empty,
                    "Não foi possível interpretar os jogos. Use apenas dezenas separadas por vírgula e um jogo por linha (ou separados por \"|\").");
            }

            return View("ConfResultado", modelo);
        }

        // ------------------------------------------------------------------
        // Utilitário: conversão da string copiada do site da Caixa
        // ------------------------------------------------------------------

        [HttpGet]
        public IActionResult TransformarStringCaixa()
        {
            return View(new TransformarStringViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult TransformarStringCaixa(TransformarStringViewModel modelo)
        {
            modelo ??= new TransformarStringViewModel();

            if (!ModelState.IsValid || string.IsNullOrWhiteSpace(modelo.Jogos))
            {
                return View(modelo);
            }

            var convertidos = new List<string>();
            var invalidos = 0;

            foreach (var bloco in modelo.Jogos.Split(
                '|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var limpo = bloco.Replace(" ", string.Empty);

                // Cada dezena ocupa dois dígitos: quantidade ímpar ou caracteres
                // não numéricos indicam que o texto colado está fora do padrão.
                if (limpo.Length == 0)
                {
                    continue;
                }

                if (limpo.Length % 2 != 0 || !limpo.All(char.IsDigit))
                {
                    invalidos++;
                    continue;
                }

                var dezenas = new List<string>();
                for (var posicao = 0; posicao < limpo.Length; posicao += 2)
                {
                    dezenas.Add(int.Parse(limpo.Substring(posicao, 2)).ToString());
                }

                convertidos.Add(string.Join(",", dezenas));
            }

            if (invalidos > 0)
            {
                ModelState.AddModelError(string.Empty,
                    $"Não foi possível converter {invalidos} bloco(s): cada jogo precisa ter uma quantidade par de dígitos numéricos.");
            }

            modelo.JogosConvertidos = convertidos;

            // Mantém o mesmo formato de saída anterior (jogo seguido de "|"),
            // pronto para colar no campo "Jogos realizados".
            var saida = new StringBuilder();
            foreach (var jogo in convertidos)
            {
                saida.Append(jogo).Append('|').AppendLine();
            }

            modelo.Resultado = saida.ToString();

            return View(modelo);
        }

        // ------------------------------------------------------------------

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        // ------------------------------------------------------------------
        // Auxiliares
        // ------------------------------------------------------------------

        /// <summary>
        /// Aceita um jogo por linha ou separado por "|" e devolve o formato
        /// interno (jogos separados por "|"), ignorando linhas vazias.
        /// </summary>
        private static string NormalizarJogos(string jogos)
        {
            var partes = (jogos ?? string.Empty)
                .Replace("\r\n", "|")
                .Replace('\n', '|')
                .Replace('\r', '|')
                .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(parte => !string.IsNullOrWhiteSpace(parte));

            return string.Join("|", partes);
        }

        private static AbaNav[] AbasJogoBase(JogosCaixa jogo)
        {
            var gerados = jogo?.JogosDaSorte?.Count ?? 0;

            return new[]
            {
                new AbaNav("parametros", "Gerar números", "bi-sliders", ativa: true),
                new AbaNav("gerados", "Números gerados", "bi-grid-3x3-gap",
                    contador: gerados > 0 ? gerados.ToString() : null),
                new AbaNav("script", "Script da Caixa", "bi-code-slash"),
                new AbaNav("estatisticas", "Histórico e estatísticas", "bi-graph-up")
            };
        }

        private static AbaNav[] AbasJogoAnimais(JogoAnimaisBigodeBusinessObject negocio)
        {
            var gerados = negocio?.JogosCaixaBase?.JogosDaSorte?.Count ?? 0;
            var historico = negocio?.MilharHistorico?.Count ?? 0;

            return new[]
            {
                new AbaNav("parametros", "Gerar números", "bi-sliders", ativa: true),
                new AbaNav("gerados", "Números gerados", "bi-grid-3x3-gap",
                    contador: gerados > 0 ? gerados.ToString() : null),
                new AbaNav("historico", "Histórico", "bi-clock-history",
                    contador: historico > 0 ? historico.ToString() : null)
            };
        }

        /// <summary>Nome amigável da loteria (usado no título da página).</summary>
        private static string NomeLoteca(TipoConcurso tipo) => tipo switch
        {
            TipoConcurso.MegaSena => "Mega Sena",
            TipoConcurso.TimeMania => "Timemania",
            TipoConcurso.LotoFacil => "Loto Fácil",
            TipoConcurso.DuplaSena => "Dupla Sena",
            TipoConcurso.DiaDeSorte => "Dia de Sorte",
            TipoConcurso.Quina => "Quina",
            TipoConcurso.JogoDosAnimais => "Dos Animais",
            _ => "Gerar jogos"
        };

        /// <summary>Resumo das regras da loteria exibido abaixo do título.</summary>
        private static string DescreverLoteca(TipoConcurso tipo, JogosCaixa jogo)
        {
            if (jogo == null)
            {
                return null;
            }

            return string.Format(
                "{0} dezena(s) por jogo · {1} sorteada(s) por concurso · dezenas de {2} a {3}",
                jogo.QuantidadeDezenasJogoMinimoNumerosEscolher,
                jogo.QuantidadeDezenasSorteadasEmConcurso,
                jogo.DezenaMinimaPossivel,
                jogo.DezenaMaximaPossivel);
        }
    }
}


