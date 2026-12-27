using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Controllers
{
    /// <summary>
    /// Cadastro dos participantes: corrige nomes e junta os cadastros da mesma
    /// pessoa (o extrato corta o nome do pagador e o PIX pode criar um cadastro a mais).
    /// </summary>
    [Authorize]
    public class ParticipantesController : Controller
    {
        /// <summary>TempData com "removerId:manterId" da unificação proposta ao renomear.</summary>
        private const string ChaveSugestao = "UnificarSugestao";

        private readonly IParticipanteRepository _participantes;
        private readonly IAceiteRegrasRepository _aceites;

        public ParticipantesController(IParticipanteRepository participantes, IAceiteRegrasRepository aceites)
        {
            _participantes = participantes;
            _aceites = aceites;
        }

        [HttpGet]
        public IActionResult Index()
        {
            var participantes = _participantes.Listar();

            return View(new ParticipantesViewModel
            {
                Participantes = participantes,
                Duplicados = ParticipanteRepository.GruposDeDuplicados(participantes),
                Aceites = _aceites.UltimoPorNome()
            });
        }

        /// <summary>Aceites das regras registrados no site, do mais recente para o mais antigo.</summary>
        [HttpGet]
        public IActionResult Aceites()
        {
            return View(_aceites.Listar());
        }

        /// <summary>Exclui um aceite (por exemplo, a pedido do titular dos dados).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExcluirAceite(long id)
        {
            if (_aceites.Excluir(id))
            {
                TempData["Mensagem"] = "Aceite excluído.";
            }
            else
            {
                TempData["Erro"] = "Aceite não encontrado.";
            }

            return RedirectToAction(nameof(Aceites));
        }

        [HttpGet]
        public IActionResult Editar(int id)
        {
            var participante = _participantes.Obter(id);

            if (participante == null)
            {
                return NotFound();
            }

            return View(new ParticipanteEditarViewModel { Participante = participante, Sugestao = Sugestao(participante) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Renomear(int id, string nome)
        {
            try
            {
                var resultado = _participantes.Renomear(id, nome);

                if (resultado.MesmoNomeId is int outroId)
                {
                    // Nada mudou: a tela mostra os dois para o administrador confirmar a unificação.
                    TempData[ChaveSugestao] = $"{id}:{outroId}";
                    return RedirectToAction(nameof(Editar), null, new { id }, "sugestao");
                }

                TempData["Mensagem"] = $"Nome trocado para {resultado.Nome}.";
                return RedirectToAction(nameof(Index), null, $"p{id}");
            }
            catch (ArgumentException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Editar), new { id });
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Index));
            }
        }

        /// <param name="manterId">O cadastro escolhido para ficar.</param>
        /// <param name="ids">Os cadastros a juntar nele (pode incluir o próprio <paramref name="manterId"/>).</param>
        /// <param name="secao">
        /// De onde veio o pedido, para voltar a ela se algo der errado: "todos" (os
        /// cadastros marcados em "Agrupar participantes") ou os possíveis duplicados.
        /// </param>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Unificar(int manterId, int[] ids, string secao = null)
        {
            var voltar = secao == "todos" ? "todos" : "duplicados";

            if (manterId <= 0 || ids == null || !ids.Any(id => id != manterId))
            {
                TempData["Erro"] = "Escolha o nome que fica e marque os cadastros da mesma pessoa para juntar a ele.";
                return RedirectToAction(nameof(Index), null, voltar);
            }

            try
            {
                var resultado = _participantes.Unificar(manterId, ids);
                TempData["Mensagem"] = $"Cadastros unificados: {Transferido(resultado)} de {Textos.Lista(resultado.Removidos)} passaram para {resultado.Mantido}.";
                return RedirectToAction(nameof(Index), null, $"p{manterId}");
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Index), null, voltar);
            }
        }

        /// <summary>
        /// Unifica de uma vez todos os pares de possíveis duplicados, cada um no
        /// nome proposto (o mais completo). Os grupos de três ou mais e os pares no
        /// mesmo concurso ficam na tela para o administrador resolver um a um.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UnificarTodos()
        {
            // Os grupos são calculados de novo: a tela pode estar desatualizada.
            var grupos = ParticipanteRepository.GruposDeDuplicados(_participantes.Listar());
            var unificados = new List<string>();
            var erros = new List<string>();

            foreach (var grupo in grupos.Where(g => g.UnificaDeUmaVez))
            {
                try
                {
                    var resultado = _participantes.Unificar(grupo.Cadastros[0].Id, new[] { grupo.Cadastros[1].Id });
                    unificados.Add($"{Textos.Lista(resultado.Removidos)} em {resultado.Mantido}");
                }
                catch (InvalidOperationException ex)
                {
                    erros.Add(ex.Message);
                }
            }

            var restantes = grupos.Count - unificados.Count;
            var mensagem = unificados.Count == 0
                ? "Nenhum par para unificar de uma vez."
                : unificados.Count == 1
                    ? $"1 par unificado: {unificados[0]}."
                    : $"{unificados.Count} pares unificados: {Textos.Lista(unificados)}.";

            if (restantes > 0)
            {
                mensagem += restantes == 1
                    ? " Falta 1 grupo para resolver um a um."
                    : $" Faltam {restantes} grupos para resolver um a um.";
            }

            if (unificados.Count > 0)
            {
                TempData["Mensagem"] = mensagem;
            }

            if (erros.Count > 0 || unificados.Count == 0)
            {
                TempData["Erro"] = unificados.Count == 0 ? string.Join(" ", erros.Prepend(mensagem)) : string.Join(" ", erros);
            }

            return RedirectToAction(nameof(Index), null, "duplicados");
        }

        /// <summary>
        /// Marca ou desmarca o cadastro como do administrador, isento do limite de
        /// aporte por concurso (cláusula 3). Sem a caixa marcada, desmarca.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Administrador(int id, bool administrador)
        {
            try
            {
                var mudou = _participantes.DefinirAdministrador(id, administrador);

                TempData["Mensagem"] = !mudou
                    ? "Nada mudou."
                    : administrador
                        ? "Cadastro marcado como do administrador: fica isento do limite por concurso."
                        : "Cadastro desmarcado como do administrador: volta a valer o limite por concurso.";
                return RedirectToAction(nameof(Editar), null, new { id }, "limite");
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Index));
            }
        }

        /// <summary>A unificação proposta ao renomear este participante, se for o caso.</summary>
        private GrupoDeCadastros Sugestao(ResumoParticipante participante)
        {
            var ids = (TempData[ChaveSugestao] as string)?.Split(':');

            if (ids is not { Length: 2 } || ids[0] != participante.Id.ToString() || !int.TryParse(ids[1], out var outroId))
            {
                return null;
            }

            var outro = _participantes.Obter(outroId);
            return outro == null ? null : GrupoDeCadastros.De(new[] { outro, participante });
        }

        private static string Transferido(ResultadoUnificacao resultado)
        {
            var partes = new List<string>();

            if (resultado.Apostas > 0)
            {
                partes.Add(resultado.Apostas == 1 ? "1 aposta" : $"{resultado.Apostas} apostas");
            }

            if (resultado.Pix > 0)
            {
                partes.Add($"{resultado.Pix} PIX");
            }

            if (resultado.Lancamentos > 0)
            {
                partes.Add(resultado.Lancamentos == 1 ? "1 lançamento da carteira" : $"{resultado.Lancamentos} lançamentos da carteira");
            }

            return partes.Count == 0 ? "os dados" : Textos.Lista(partes);
        }
    }
}
