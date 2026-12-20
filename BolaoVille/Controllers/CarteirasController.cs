using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Extrato;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace BolaoVille.Controllers
{
    /// <summary>
    /// Carteira dos participantes: os PIX do extrato entram aqui (criando o
    /// participante, se preciso), e o saldo de cada um é vinculado aos
    /// concursos. Também guarda os prêmios e os lançamentos manuais.
    /// </summary>
    [Authorize]
    public class CarteirasController : Controller
    {
        private const decimal ValorMaximo = ValorDigitado.ValorMaximo;
        private const long TamanhoMaximoExtrato = 15 * 1024 * 1024;

        private readonly ICarteiraRepository _carteiras;
        private readonly IConcursoRepository _concursos;
        private readonly IResultadosOficiais _resultadosOficiais;
        private readonly ConcursoService _servico;
        private readonly ILeitorExtrato _leitorExtrato;

        public CarteirasController(ICarteiraRepository carteiras, IConcursoRepository concursos,
            IResultadosOficiais resultadosOficiais, ConcursoService servico, ILeitorExtrato leitorExtrato)
        {
            _carteiras = carteiras;
            _concursos = concursos;
            _resultadosOficiais = resultadosOficiais;
            _servico = servico;
            _leitorExtrato = leitorExtrato;
        }

        public IActionResult Index()
        {
            return View(_carteiras.ListarSaldos());
        }

        // ------------------------------------------------------------------
        // PIX do extrato bancário: entram na carteira de cada participante
        // ------------------------------------------------------------------

        /// <summary>
        /// Lê o extrato e mostra os PIX recebidos para revisão: PDF (por OCR), OFX
        /// ou CSV (texto pronto, com o nome inteiro do pagador).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanhoMaximoExtrato + 64 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = TamanhoMaximoExtrato + 64 * 1024)]
        public IActionResult LerExtrato(IFormFile arquivo)
        {
            if (arquivo == null || arquivo.Length == 0 || arquivo.Length > TamanhoMaximoExtrato)
            {
                TempData["Erro"] = "Selecione o extrato em PDF, OFX ou CSV (até 15 MB).";
                return RedirectToAction(nameof(Index));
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
                        return RedirectToAction(nameof(Index));
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return RedirectToAction(nameof(Index));
            }

            var recebidos = extrato.PixRecebidos.OrderBy(l => l.DataHora).ToList();
            var modelo = new RevisarPixViewModel
            {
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
            var reconhecidos = _carteiras.ReconhecerParticipantes(modelo.Linhas.Select(l => l.NomeExtrato));
            foreach (var linha in modelo.Linhas)
            {
                if (linha.NomeExtrato != null && reconhecidos.GetValueOrDefault(linha.NomeExtrato) is string existente)
                {
                    linha.Participante = existente;
                }
            }

            PrepararRevisao(modelo, marcarNovos: true);
            return View("RevisarPix", modelo);
        }

        /// <summary>
        /// Importa os PIX marcados na revisão: cria o participante que ainda não
        /// existe e lança cada PIX como entrada na carteira dele. Com algum PIX
        /// marcado com valor ou nome inválido, nada é importado e a revisão volta
        /// com o problema apontado.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ImportarPix(RevisarPixViewModel modelo)
        {
            modelo ??= new RevisarPixViewModel();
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
                return RedirectToAction(nameof(Index));
            }

            var comProblema = selecionados.Count(l => l.Problema != null);

            if (comProblema > 0)
            {
                modelo.Erro = $"{comProblema} PIX marcado(s) com problema. Nada foi importado: corrija ou desmarque e importe de novo.";
                PrepararRevisao(modelo, marcarNovos: false);
                return View("RevisarPix", modelo);
            }

            try
            {
                var resultado = _carteiras.ImportarPix(selecionados
                    .Select(l => new PixParaImportar(l.DataHora, l.Documento, l.Historico, l.NomeExtrato, l.Participante.Trim(), l.Valor))
                    .ToList());

                TempData["Mensagem"] = $"{resultado.Importados} PIX importado(s), total de {resultado.ValorImportado:C}, lançado(s) como entrada na carteira de cada participante. " +
                    "Para usar o saldo num concurso, abra o concurso e vincule os participantes."
                    + (resultado.JaImportados > 0 ? $" {resultado.JaImportados} já estava(m) importado(s) e foi(ram) ignorado(s)." : string.Empty);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// PIX já importados e participantes novos da revisão. Com
        /// <paramref name="marcarNovos"/>, marca para importar os ainda não
        /// importados; senão, mantém a marcação feita pelo administrador.
        /// </summary>
        private void PrepararRevisao(RevisarPixViewModel modelo, bool marcarNovos)
        {
            var linhas = modelo.Linhas;
            var jaImportados = _carteiras.PixJaImportados(linhas
                .Select(l => new PixParaImportar(l.DataHora, l.Documento, l.Historico, l.NomeExtrato, l.Participante, l.Valor))
                .ToList());
            var cadastrados = _carteiras.NomesCadastrados(linhas.Select(l => l.Participante));

            for (var i = 0; i < linhas.Count; i++)
            {
                var linha = linhas[i];
                linha.JaImportadoEm = jaImportados[i];
                linha.Selecionado = jaImportados[i] == null && (marcarNovos || linha.Selecionado);
                linha.ParticipanteNovo = !string.IsNullOrWhiteSpace(linha.Participante)
                    && !cadastrados.Contains(ConcursoRepository.NormalizarNome(linha.Participante));
            }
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

            if (linha.Valor > ValorMaximo)
            {
                return $"O valor passa do limite de {ValorMaximo:C}.";
            }

            if (string.IsNullOrWhiteSpace(linha.Participante) || linha.Participante.Trim().Length > ParticipanteRepository.TamanhoMaximoNome)
            {
                return $"Informe o nome do participante (até {ParticipanteRepository.TamanhoMaximoNome} caracteres).";
            }

            return null;
        }

        /// <summary>Exclui um PIX importado na carteira (por exemplo, atribuído à pessoa errada).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExcluirPix(int id, long pixId)
        {
            try
            {
                if (_carteiras.ExcluirPix(id, pixId))
                {
                    TempData["Mensagem"] = "PIX excluído: o valor saiu da carteira.";
                }
                else
                {
                    TempData["Erro"] = "PIX não encontrado nesta carteira (os PIX dos concursos anteriores à carteira ficam com o concurso).";
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Participante), new { id });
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
                    TempData["Erro"] = "Só os lançamentos manuais podem ser excluídos aqui. As apostas acompanham o valor vinculado em cada concurso; o prêmio sai pelo botão Desfazer pagamento.";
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
        /// concurso encerrado (proporcional à cota: o valor vinculado ao concurso).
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

        // ------------------------------------------------------------------
        // Fundo de reserva (cláusulas 7 e 14 do contrato)
        // ------------------------------------------------------------------

        /// <summary>Tamanho máximo da descrição das despesas pagas com o fundo.</summary>
        public const int TamanhoDescricaoDespesas = 300;

        /// <summary>
        /// Distribui nas carteiras o saldo do fundo de reserva (o fundo menos as
        /// despesas pagas com ele), na mesma proporção do prêmio. Só com o prêmio
        /// já pago e depois do prazo para reclamações.
        /// </summary>
        /// <param name="despesas">Despesas pagas com o fundo (impostos, honorários); vazio é zero.</param>
        /// <param name="descricaoDespesas">Em que as despesas foram usadas; obrigatória quando há despesas.</param>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DistribuirReserva(string concursoId, decimal? despesas, string descricaoDespesas)
        {
            var concurso = _concursos.Obter(concursoId);

            if (concurso == null)
            {
                return NotFound();
            }

            var impedimento = ConcursoService.ImpedimentoDistribuicaoReserva(
                concurso, _carteiras.ObterPagamentoPremio(concurso.Id) != null, ProximoConcursoViewModel.HojeNoBrasil());
            var fundo = ConcursoService.FundoReserva(concurso);
            var gasto = despesas ?? 0m;
            var descricao = descricaoDespesas?.Trim();
            var erro = impedimento
                ?? (ModelState.TryGetValue(nameof(despesas), out var lido) && lido.Errors.Count > 0 ? $"Distribuição não lançada: {lido.Errors[0].ErrorMessage}" : null)
                ?? (gasto < 0 ? "As despesas não podem ser negativas." : null)
                ?? (gasto > 0 && string.IsNullOrEmpty(descricao) ? "Informe em que as despesas foram usadas (ex.: honorários do contador, imposto)." : null)
                ?? (descricao?.Length > TamanhoDescricaoDespesas ? $"A descrição das despesas pode ter até {TamanhoDescricaoDespesas} caracteres." : null)
                ?? (gasto > fundo ? $"As despesas ({gasto:C}) passam do fundo de reserva ({fundo:C})." : null)
                ?? (gasto == fundo ? "As despesas usaram o fundo de reserva inteiro: não sobra valor para distribuir." : null);

            if (erro != null)
            {
                TempData["Erro"] = erro;
                return VoltarAoConcurso(concurso.Id, "fundo-reserva");
            }

            try
            {
                var valor = fundo - gasto;
                var partes = ConcursoService.CalcularReserva(concurso, valor);
                var distribuicao = _carteiras.DistribuirReserva(concurso.Id, partes.ToDictionary(p => p.Nome, p => p.Valor), fundo, gasto, descricao);
                var restante = valor - distribuicao.Total;

                TempData["Mensagem"] = $"Fundo de reserva distribuído na carteira de {distribuicao.Participantes} participante(s), total de {distribuicao.Total:C}."
                    + (restante > 0 ? $" {restante:C} fica com o administrador (parte da margem e centavos do arredondamento)." : string.Empty);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return VoltarAoConcurso(concurso.Id, "fundo-reserva");
        }

        /// <summary>
        /// Desfaz a distribuição do fundo de reserva do concurso em todas as
        /// carteiras. Pode ser chamado do concurso ou do extrato de um participante.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DesfazerReserva(string concursoId, int? participanteId)
        {
            try
            {
                var removidos = _carteiras.DesfazerReserva(concursoId);

                if (removidos > 0)
                {
                    TempData["Mensagem"] = $"Distribuição do fundo de reserva desfeita: {removidos} lançamento(s) removido(s) das carteiras.";
                }
                else
                {
                    TempData["Erro"] = "Não há distribuição do fundo de reserva lançada para este concurso.";
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return participanteId.HasValue
                ? RedirectToAction(nameof(Participante), new { id = participanteId.Value })
                : VoltarAoConcurso(concursoId, "fundo-reserva");
        }

        private IActionResult VoltarAoConcurso(string concursoId, string cartao = "pagamento-premio") =>
            Redirect(Url.Action("Editar", "Admin", new { id = concursoId }) + "#" + cartao);
    }
}
