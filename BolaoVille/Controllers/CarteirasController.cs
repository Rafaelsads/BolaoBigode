using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using BolaoVille.Services.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Globalization;
using System.Linq;

namespace BolaoVille.Controllers
{
    /// <summary>
    /// Carteira dos participantes: tudo o que cada um depositou (PIX e
    /// avulso), gastou e ganhou (prêmios) nos concursos, mais os lançamentos manuais.
    /// </summary>
    [Authorize]
    public class CarteirasController : Controller
    {
        private const decimal ValorMaximo = ValorDigitado.ValorMaximo;

        private readonly ICarteiraRepository _carteiras;
        private readonly IConcursoRepository _concursos;
        private readonly IResultadosOficiais _resultadosOficiais;
        private readonly ConcursoService _servico;

        public CarteirasController(ICarteiraRepository carteiras, IConcursoRepository concursos,
            IResultadosOficiais resultadosOficiais, ConcursoService servico)
        {
            _carteiras = carteiras;
            _concursos = concursos;
            _resultadosOficiais = resultadosOficiais;
            _servico = servico;
        }

        public IActionResult Index()
        {
            return View(_carteiras.ListarSaldos());
        }

        [HttpGet]
        public IActionResult Participante(int id)
        {
            var extrato = _carteiras.ObterExtrato(id);

            if (extrato == null)
            {
                return NotFound();
            }

            return View(new CarteiraParticipanteViewModel
            {
                Extrato = extrato,
                Novo = new LancamentoManualViewModel { ParticipanteId = id, Data = CarteiraRepository.AgoraNoBrasil() }
            });
        }

        /// <summary>Crédito ou débito lançado pelo administrador.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Lancar([Bind(Prefix = "Novo")] LancamentoManualViewModel modelo)
        {
            var valorInvalido = ModelState.TryGetValue("Novo.Valor", out var lido) && lido.Errors.Count > 0;

            if (!valorInvalido && (modelo.Valor is not > 0 || modelo.Valor > ValorMaximo))
            {
                ModelState.AddModelError(nameof(modelo.Valor), "Informe um valor maior que zero.");
            }

            if (!ModelState.IsValid)
            {
                TempData["Erro"] = valorInvalido
                    ? $"Lançamento não feito: {lido.Errors[0].ErrorMessage}"
                    : "Confira os dados do lançamento: valor maior que zero, data válida e descrição de até 200 caracteres.";
                return RedirectToAction(nameof(Participante), new { id = modelo.ParticipanteId });
            }

            var valor = modelo.Entrada ? modelo.Valor.Value : -modelo.Valor.Value;

            try
            {
                _carteiras.LancarManual(modelo.ParticipanteId, modelo.Data ?? CarteiraRepository.AgoraNoBrasil(), modelo.Descricao, valor);
                TempData["Mensagem"] = (modelo.Entrada ? "Crédito" : "Débito") + $" de {Math.Abs(valor):C} lançado.";

                var saldo = _carteiras.ObterSaldo(modelo.ParticipanteId);
                if (valor < 0 && saldo < 0)
                {
                    TempData["Erro"] = $"Atenção: o débito deixou a carteira negativa ({saldo:C}). Se foi engano, exclua o lançamento.";
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Participante), new { id = modelo.ParticipanteId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExcluirLancamento(int id, long lancamentoId)
        {
            try
            {
                if (_carteiras.ExcluirManual(id, lancamentoId))
                {
                    TempData["Mensagem"] = "Lançamento excluído.";
                }
                else
                {
                    TempData["Erro"] = "Só os lançamentos manuais podem ser excluídos aqui. PIX, avulso e apostas acompanham o concurso; o prêmio sai pelo botão Desfazer pagamento.";
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Participante), new { id });
        }

        // ------------------------------------------------------------------
        // Pagamento do prêmio de concurso encerrado
        // ------------------------------------------------------------------

        /// <summary>
        /// Credita na carteira de cada participante a parte dele no prêmio do
        /// concurso encerrado (proporcional à cota: aposta + saldo em conta).
        /// </summary>
        /// <param name="premioConfirmado">
        /// Valor do prêmio digitado pelo administrador; obrigatório (e igual ao
        /// Prêmio do concurso) quando não há conferência completa dos jogos.
        /// </param>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult LancarPremios(string concursoId, decimal? premioConfirmado)
        {
            var concurso = _concursos.Obter(concursoId);

            if (concurso == null)
            {
                return NotFound();
            }

            var oficial = concurso.NumeroConcurso.HasValue
                ? _resultadosOficiais.ObterConcurso(concurso.Loteria, concurso.NumeroConcurso.Value)
                : null;
            var conferencia = _servico.Conferir(concurso, oficial).Conferencia;
            var impedimento = ConcursoService.ImpedimentoPagamentoPremio(concurso, conferencia);

            if (impedimento != null)
            {
                TempData["Erro"] = impedimento;
                return VoltarAoConcurso(concurso.Id);
            }

            if (ConcursoService.PagamentoExigeConfirmacao(conferencia) && premioConfirmado != concurso.Premio)
            {
                TempData["Erro"] = ModelState.TryGetValue(nameof(premioConfirmado), out var lido) && lido.Errors.Count > 0
                    ? $"Pagamento não lançado: {lido.Errors[0].ErrorMessage}"
                    : $"O valor digitado não confere com o Prêmio do concurso ({concurso.Premio:C}). " +
                        "Se o bolão recebeu outro valor, corrija o campo Prêmio e salve o concurso antes de lançar.";
                return VoltarAoConcurso(concurso.Id);
            }

            try
            {
                var saldos = ConcursoService.CalcularPremios(concurso);
                var cultura = CultureInfo.GetCultureInfo("pt-BR");
                var descricao = $"Rateio do prêmio de {concurso.Premio.ToString("C", cultura)} " +
                    $"({(concurso.PercentualParticipantes / 100m).ToString("P0", cultura)} aos participantes)";
                var pagamento = _carteiras.LancarPremios(concurso.Id, saldos.ToDictionary(s => s.Nome, s => s.Valor), descricao);

                TempData["Mensagem"] = $"Prêmio lançado na carteira de {pagamento.Participantes} participante(s), total de {pagamento.Total:C}.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return VoltarAoConcurso(concurso.Id);
        }

        /// <summary>
        /// Desfaz o pagamento do prêmio do concurso em todas as carteiras.
        /// Pode ser chamado do concurso ou do extrato de um participante.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DesfazerPremios(string concursoId, int? participanteId)
        {
            try
            {
                var removidos = _carteiras.DesfazerPremios(concursoId);

                if (removidos > 0)
                {
                    TempData["Mensagem"] = $"Pagamento do prêmio desfeito: {removidos} lançamento(s) removido(s) das carteiras.";
                }
                else
                {
                    TempData["Erro"] = "Não há pagamento de prêmio lançado para este concurso.";
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return participanteId.HasValue
                ? RedirectToAction(nameof(Participante), new { id = participanteId.Value })
                : VoltarAoConcurso(concursoId);
        }

        private IActionResult VoltarAoConcurso(string concursoId) =>
            Redirect(Url.Action("Editar", "Admin", new { id = concursoId }) + "#pagamento-premio");
    }
}
