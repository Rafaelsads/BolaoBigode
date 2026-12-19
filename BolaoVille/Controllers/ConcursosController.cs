using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Controllers
{
    /// <summary>Páginas públicas dos concursos do bolão (sem login).</summary>
    public class ConcursosController : Controller
    {
        private readonly IConcursoRepository _concursos;
        private readonly ConcursoService _servico;
        private readonly BolaoOptions _bolao;
        private readonly IResultadosOficiais _resultados;
        private readonly IParticipanteRepository _participantes;
        private readonly ICarteiraRepository _carteiras;

        public ConcursosController(IConcursoRepository concursos, ConcursoService servico, IOptions<BolaoOptions> bolao,
            IResultadosOficiais resultados, IParticipanteRepository participantes, ICarteiraRepository carteiras)
        {
            _concursos = concursos;
            _servico = servico;
            _bolao = bolao.Value;
            _resultados = resultados;
            _participantes = participantes;
            _carteiras = carteiras;
        }

        /// <summary>Todos os concursos, com filtros opcionais por modalidade, situação e ano do sorteio.</summary>
        public IActionResult Index(TipoConcurso? loteria, SituacaoConcurso? situacao, int? ano)
        {
            return View(ConcursosIndexViewModel.Criar(_concursos.Listar(), loteria, situacao, ano));
        }

        public IActionResult Detalhe(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            return View(ConcursoViewModel.Criar(concurso, _servico, _resultados));
        }

        /// <summary>Planilha do concurso no formato enviado ao grupo (pronta para imprimir/salvar em PDF).</summary>
        public IActionResult Planilha(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            return View(ModeloPlanilha(concurso));
        }

        /// <summary>
        /// Só a planilha, sem o menu do site (como na impressão), para compartilhar
        /// o link. Sem <paramref name="id"/>, a do último concurso em aberto (o que
        /// ainda recebe participações ou espera o sorteio); sem nenhum, a do mais recente.
        /// </summary>
        [HttpGet("planilha/{id?}")]
        public IActionResult SoPlanilha(string id)
        {
            var concurso = string.IsNullOrEmpty(id) ? _concursos.ObterUltimoEmAberto() : _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            return View(ModeloPlanilha(concurso));
        }

        private PlanilhaViewModel ModeloPlanilha(Concurso concurso) =>
            new() { Dados = ConcursoViewModel.Criar(concurso, _servico, _resultados), Bolao = _bolao };

        /// <summary>
        /// Procura o participante pelo nome (pelo menos 3 letras). Com um só nome
        /// encontrado, ou com o nome exato, vai direto para a página dele.
        /// </summary>
        [HttpGet("participante")]
        public IActionResult BuscarParticipante(string nome)
        {
            NaoIndexar();
            var termo = nome?.Trim() ?? string.Empty;

            if (!BuscaParticipanteViewModel.PodeProcurar(termo))
            {
                return View(new BuscaParticipanteViewModel { Termo = termo, CurtoDemais = termo.Length > 0 });
            }

            var nomes = ProcurarNomes(termo);

            if (nomes.Count == 1 || (nomes.Count > 1 && ConcursoRepository.NormalizarNome(nomes[0]) == ConcursoRepository.NormalizarNome(termo)))
            {
                return RedirectToAction(nameof(Participante), new { nome = nomes[0] });
            }

            return View(ModeloBusca(termo, nomes));
        }

        /// <summary>
        /// Página pública do participante: os concursos de que fez parte, com o valor
        /// apostado e o prêmio. Fica fora dos buscadores e não mostra o saldo da
        /// carteira. O nome pode ter barra (casais e grupos): por isso o <c>**</c>.
        /// </summary>
        [HttpGet("participante/{**nome}")]
        public IActionResult Participante(string nome)
        {
            if (string.IsNullOrWhiteSpace(nome))
            {
                return RedirectToAction(nameof(BuscarParticipante));
            }

            NaoIndexar();

            // O servidor não decodifica a barra (%2F) do endereço; os links do site já a mandam sem codificar.
            nome = nome.Replace("%2F", "/", StringComparison.OrdinalIgnoreCase);
            var concursos = nome.Length > ParticipanteRepository.TamanhoMaximoNome
                ? Array.Empty<Concurso>()
                : _concursos.ListarDoParticipante(nome);

            if (concursos.Count == 0)
            {
                // Nome errado ou incompleto: mostra os parecidos, com o código 404.
                Response.StatusCode = StatusCodes.Status404NotFound;
                var termo = nome.Trim();
                var nomes = BuscaParticipanteViewModel.PodeProcurar(termo) ? ProcurarNomes(termo) : Array.Empty<string>();
                return View(nameof(BuscarParticipante), ModeloBusca(termo, nomes, nomeInexistente: true));
            }

            var premiosPagos = _carteiras.ObterCreditosDosConcursos().PremioPago;
            var aConferir = concursos.Where(c => c.Situacao == SituacaoConcurso.Encerrado && !premiosPagos.Contains(c.Id));
            var oficiais = _resultados.ObterDosConcursos(aConferir);

            return View(ParticipanteViewModel.Criar(nome, concursos, _servico, oficiais, premiosPagos,
                _carteiras.ObterCreditosDoParticipante(nome)));
        }

        /// <summary>Um nome a mais que o mostrado, para saber se há mais.</summary>
        private IReadOnlyList<string> ProcurarNomes(string termo) =>
            termo.Length > ParticipanteRepository.TamanhoMaximoNome
                ? Array.Empty<string>()
                : _participantes.BuscarNomes(termo, BuscaParticipanteViewModel.MaximoNomes + 1);

        private static BuscaParticipanteViewModel ModeloBusca(string termo, IReadOnlyList<string> nomes,
            bool nomeInexistente = false) =>
            new()
            {
                Termo = termo,
                Nomes = nomes.Take(BuscaParticipanteViewModel.MaximoNomes).ToList(),
                HaMais = nomes.Count > BuscaParticipanteViewModel.MaximoNomes,
                NomeInexistente = nomeInexistente
            };

        /// <summary>Páginas com nomes de pessoas: os buscadores não devem guardar.</summary>
        private void NaoIndexar() => Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

        /// <summary>Abre o PDF do comprovante no navegador.</summary>
        public IActionResult Comprovante(string id, string arquivo)
        {
            var concurso = _concursos.Obter(id);
            var comprovante = concurso?.Comprovantes.Find(c => c.Arquivo == arquivo);
            var conteudo = comprovante == null ? null : _concursos.AbrirComprovante(id, arquivo);

            if (conteudo == null)
            {
                return NotFound();
            }

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Content-Disposition"] = $"inline; filename=\"{arquivo}\"";
            return File(conteudo, "application/pdf");
        }
    }
}
