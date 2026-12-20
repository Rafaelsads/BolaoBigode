using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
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
    /// Participantes de um concurso: vinculação com o saldo da carteira (o saldo
    /// vira aposta no concurso), troca de valor e remoção.
    /// </summary>
    [Authorize]
    [Route("Admin/[action]/{id?}")]
    public class ParticipantesDoConcursoController : Controller
    {
        private readonly IConcursoRepository _concursos;
        private readonly ICarteiraRepository _carteiras;
        private readonly decimal _limiteAporte;

        public ParticipantesDoConcursoController(IConcursoRepository concursos, ICarteiraRepository carteiras, IOptions<BolaoOptions> bolao)
        {
            _concursos = concursos;
            _carteiras = carteiras;
            _limiteAporte = bolao.Value.LimiteAportePorConcurso;
        }

        /// <summary>
        /// Participantes com saldo na carteira, por nome, com o valor a vincular
        /// já preenchido com o saldo de cada um.
        /// </summary>
        [HttpGet]
        public IActionResult VincularParticipantes(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            return View(MontarVinculacao(concurso));
        }

        /// <summary>
        /// Vincula ao concurso o valor informado de cada participante: soma ao que
        /// ele já tem no concurso e sai da carteira como aposta, mesmo que passe do
        /// saldo. Com algum valor inválido, nada é vinculado e a tela volta com o problema.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult VincularParticipantes(string id, List<LinhaVinculacao> linhas)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            linhas ??= new List<LinhaVinculacao>();
            var problemas = new Dictionary<int, (string Problema, string Digitado)>();

            for (var i = 0; i < linhas.Count; i++)
            {
                var campo = $"{nameof(linhas)}[{i}].{nameof(LinhaVinculacao.Valor)}";

                if (ModelState.TryGetValue(campo, out var lido) && lido.Errors.Count > 0)
                {
                    // O texto digitado volta como estava, para corrigir.
                    problemas[i] = (lido.Errors[0].ErrorMessage, lido.AttemptedValue);
                }
                else if (linhas[i].Valor < 0 || linhas[i].Valor > ValorDigitado.ValorMaximo)
                {
                    problemas[i] = ($"Informe um valor entre zero e {ValorDigitado.ValorMaximo:C}.", null);
                }
            }

            if (problemas.Count > 0)
            {
                var modelo = MontarVinculacao(concurso, linhas, problemas);
                modelo.Erro = $"{Textos.Quantos(problemas.Count, "valor")} com problema. Nada foi vinculado: corrija e salve de novo.";
                return View(modelo);
            }

            try
            {
                var resultado = _concursos.VincularParticipantes(concurso.Id, linhas
                    .Select(l => new ValorParaVincular(l.ParticipanteId, l.Valor, l.NoConcursoAntes))
                    .ToList());

                TempData["Mensagem"] = $"{Textos.Quantos(resultado.Participantes, "participante vinculado", "participantes vinculados")} " +
                    $"a {concurso.Titulo}, total de {resultado.Total:C}. O valor saiu da carteira de cada um como aposta.";

                if (resultado.Negativos.Count > 0)
                {
                    TempData["Erro"] = "Atenção: a carteira ficou negativa para " +
                        string.Join("; ", resultado.Negativos.Select(n => $"{n.Nome} ({n.Saldo:C})")) +
                        ". O valor vinculado passou do saldo: o participante deve a diferença ao bolão.";
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(VincularParticipantes), new { id });
            }

            return this.VoltarAoConcurso(id, "participantes");
        }

        /// <summary>
        /// Tela de vinculação. Sem <paramref name="linhas"/>, cada valor vem com o
        /// saldo da carteira; com elas (formulário com problema), mantém o digitado.
        /// </summary>
        private VincularParticipantesViewModel MontarVinculacao(Concurso concurso, IReadOnlyList<LinhaVinculacao> linhas = null,
            IReadOnlyDictionary<int, (string Problema, string Digitado)> problemas = null)
        {
            var digitados = (linhas ?? Array.Empty<LinhaVinculacao>())
                .Select((l, i) => (l.ParticipanteId, l.Valor, Problema: problemas?.GetValueOrDefault(i) ?? default))
                .GroupBy(x => x.ParticipanteId)
                .ToDictionary(g => g.Key, g => g.First());

            return new VincularParticipantesViewModel
            {
                Concurso = concurso,
                Impedimento = ImpedimentoVinculacao(concurso),
                LimiteAporte = _limiteAporte,
                Linhas = _carteiras.ListarParaVincular(concurso.Id)
                    .Select(c => digitados.TryGetValue(c.ParticipanteId, out var d)
                        ? new LinhaVinculacaoTela(c, d.Valor, d.Problema.Digitado, d.Problema.Problema)
                        : new LinhaVinculacaoTela(c, c.ValorSugerido, null, null))
                    .ToList()
            };
        }

        /// <summary>Por que o concurso não recebe vinculações; <c>null</c> quando recebe.</summary>
        private string ImpedimentoVinculacao(Concurso concurso) =>
            concurso.Vinculacao(premioPago: _carteiras.ObterPagamentoPremio(concurso.Id) != null) switch
            {
                BloqueioVinculacao.AnteriorACarteira => "Este concurso é anterior à carteira: os participantes não podem ser vinculados nele.",
                BloqueioVinculacao.PremioPago => $"O prêmio de {concurso.Titulo} já foi lançado nas carteiras: os participantes não mudam mais.",
                BloqueioVinculacao.Encerrado => "O concurso está encerrado: o sorteio já aconteceu, então ninguém mais entra nele.",
                _ => null
            };

        // ------------------------------------------------------------------
        // Participantes do concurso
        // ------------------------------------------------------------------

        /// <summary>Troca o valor do participante no concurso; a aposta na carteira acompanha.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AlterarValorParticipante(string id, string nome, decimal valor)
        {
            if (_concursos.Obter(id) == null)
            {
                return NotFound();
            }

            if (ModelState.TryGetValue(nameof(valor), out var lido) && lido.Errors.Count > 0)
            {
                // Sem isto, um valor digitado errado viraria zero.
                TempData["Erro"] = $"Valor de {nome?.Trim()} não foi salvo: {lido.Errors[0].ErrorMessage}";
            }
            else if (valor > ValorDigitado.ValorMaximo)
            {
                TempData["Erro"] = $"Informe um valor até {ValorDigitado.ValorMaximo:C}.";
            }
            else
            {
                try
                {
                    _concursos.AlterarValorParticipante(id, nome, valor);
                    TempData["Mensagem"] = $"Valor de {nome?.Trim()} no concurso: {valor:C}. A aposta na carteira acompanhou.";
                }
                catch (InvalidOperationException ex)
                {
                    TempData["Erro"] = ex.Message;
                }
            }

            return this.VoltarAoConcurso(id, "participantes");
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

            return this.VoltarAoConcurso(id, "participantes");
        }
    }
}
