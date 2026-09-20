using BolaoBigode.ViewModels;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BolaoBigode.Models.Repository
{
    /// <summary>
    /// Fornece os dados do painel inicial.
    /// TODO: substituir por um repositório real (banco de dados/planilha).
    /// Enquanto o armazenamento dos participantes não existe, os números ficam
    /// aqui, e não mais embutidos no HTML da view.
    /// </summary>
    public static class DashboardDemonstracao
    {
        private const string TituloConcursoAtual = "Concurso 1776 da Timemania";

        public static DashboardViewModel Criar()
        {
            var participantes = Participantes();

            return new DashboardViewModel
            {
                TituloConcurso = TituloConcursoAtual,
                Participantes = participantes,
                Indicadores = CriarIndicadores(participantes),
                SeriesPremioEsperado = participantes
                    .OrderByDescending(p => p.PremioEsperado)
                    .Take(10)
                    .Select(p => new SerieViewModel
                    {
                        Rotulo = p.Nome,
                        Valor = p.PremioEsperado,
                        Aportantes = 1
                    })
                    .ToList()
            };
        }

        private static IReadOnlyList<IndicadorViewModel> CriarIndicadores(IReadOnlyList<ParticipanteSaldoViewModel> participantes)
        {
            var cultura = CultureInfo.GetCultureInfo("pt-BR");
            var totalAportado = participantes.Sum(p => p.AportadoNoConcurso);
            var totalPremio = participantes.Sum(p => p.PremioEsperado);
            var adimplentes = participantes.Count(p => p.Pago);
            var pendentes = participantes.Count - adimplentes;

            return new List<IndicadorViewModel>
            {
                new IndicadorViewModel
                {
                    Rotulo = "Participantes",
                    Valor = participantes.Count.ToString(cultura),
                    Detalhe = string.Format(cultura, "{0} com pagamento confirmado", adimplentes),
                    Icone = "bi-people",
                    Tom = IndicadorTom.Neutro
                },
                new IndicadorViewModel
                {
                    Rotulo = "Aportado no concurso",
                    Valor = totalAportado.ToString("C", cultura),
                    Detalhe = TituloConcursoAtual,
                    Icone = "bi-cash-stack",
                    Tom = IndicadorTom.Destaque
                },
                new IndicadorViewModel
                {
                    Rotulo = "Prêmio esperado",
                    Valor = totalPremio.ToString("C", cultura),
                    Detalhe = "Somatório da projeção por participante",
                    Icone = "bi-trophy",
                    Tom = IndicadorTom.Positivo
                },
                new IndicadorViewModel
                {
                    Rotulo = "Pendentes de pagamento",
                    Valor = pendentes.ToString(cultura),
                    Detalhe = "Participantes sem confirmação",
                    Icone = "bi-exclamation-triangle",
                    Tom = pendentes > 0 ? IndicadorTom.Atencao : IndicadorTom.Positivo
                }
            };
        }

        private static IReadOnlyList<ParticipanteSaldoViewModel> Participantes() => new List<ParticipanteSaldoViewModel>
        {
            new ParticipanteSaldoViewModel { Nome = "Edson Canivete", PercentualRelativo = 4.83m, SaldoEmConta = 10.06m, AportadoNoConcurso = 10m, PremioConcursoAnterior = 0.06m, PremioEsperado = 579212.12m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Rossi", PercentualRelativo = 12.36m, SaldoEmConta = 25.76m, AportadoNoConcurso = 20m, PremioConcursoAnterior = 5.76m, PremioEsperado = 1483151.52m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Rafael Felicio/Elg", PercentualRelativo = 11.02m, SaldoEmConta = 22.96m, AportadoNoConcurso = 20m, PremioConcursoAnterior = 2.96m, PremioEsperado = 1321939.39m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Cláudio", PercentualRelativo = 5.79m, SaldoEmConta = 12.06m, AportadoNoConcurso = 12m, PremioConcursoAnterior = 0.06m, PremioEsperado = 694363.64m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Jaco Jaquinho", PercentualRelativo = 1.37m, SaldoEmConta = 2.86m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 2.86m, PremioEsperado = 164666.67m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Osni Schlickmann", PercentualRelativo = 4.87m, SaldoEmConta = 10.16m, AportadoNoConcurso = 10m, PremioConcursoAnterior = 0.16m, PremioEsperado = 584969.70m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Henrique", PercentualRelativo = 0.01m, SaldoEmConta = 0.03m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 0.03m, PremioEsperado = 1727.27m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Juvenal Claudio Medeiros dos Santos", PercentualRelativo = 0.55m, SaldoEmConta = 1.15m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 1.15m, PremioEsperado = 66212.12m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Fernanda Polakowski", PercentualRelativo = 12.98m, SaldoEmConta = 27.05m, AportadoNoConcurso = 27m, PremioConcursoAnterior = 0.05m, PremioEsperado = 1557424.24m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Frederic Prusse", PercentualRelativo = 0.57m, SaldoEmConta = 1.18m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 1.18m, PremioEsperado = 67939.39m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Michel Nassib Fonseca", PercentualRelativo = 2.68m, SaldoEmConta = 5.58m, AportadoNoConcurso = 5m, PremioConcursoAnterior = 0.58m, PremioEsperado = 321272.73m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Nilson de Souza Mira Júnior", PercentualRelativo = 2.68m, SaldoEmConta = 5.59m, AportadoNoConcurso = 5m, PremioConcursoAnterior = 0.59m, PremioEsperado = 321848.48m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Ricardo Fontana", PercentualRelativo = 0.01m, SaldoEmConta = 0.03m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 0.03m, PremioEsperado = 1727.27m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Rafael Sant Anna dos Santos", PercentualRelativo = 15.12m, SaldoEmConta = 31.52m, AportadoNoConcurso = 28.84m, PremioConcursoAnterior = 2.68m, PremioEsperado = 1814787.88m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Marilia Bittencourt", PercentualRelativo = 0.55m, SaldoEmConta = 1.14m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 1.14m, PremioEsperado = 65636.36m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Alessandro", PercentualRelativo = 0m, SaldoEmConta = 0.01m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 0.01m, PremioEsperado = 575.76m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Mozer Calabaide", PercentualRelativo = 0.01m, SaldoEmConta = 0.02m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 0.02m, PremioEsperado = 1151.52m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Mainara Correa", PercentualRelativo = 5.36m, SaldoEmConta = 11.17m, AportadoNoConcurso = 10m, PremioConcursoAnterior = 1.17m, PremioEsperado = 643121.21m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "Edson Emanoel Antoniassi Lopes", PercentualRelativo = 7.76m, SaldoEmConta = 16.17m, AportadoNoConcurso = 15m, PremioConcursoAnterior = 1.17m, PremioEsperado = 931000.00m, Pago = true },
            new ParticipanteSaldoViewModel { Nome = "José Prefeitura", PercentualRelativo = 0.57m, SaldoEmConta = 1.18m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 1.18m, PremioEsperado = 67939.39m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Diniz Polakowski", PercentualRelativo = 0.02m, SaldoEmConta = 0.05m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 0.05m, PremioEsperado = 2878.79m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Silvani Tambosi", PercentualRelativo = 0.01m, SaldoEmConta = 0.03m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 0.03m, PremioEsperado = 1727.27m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Melissa Prefeitura", PercentualRelativo = 0.54m, SaldoEmConta = 1.12m, AportadoNoConcurso = 0m, PremioConcursoAnterior = 1.12m, PremioEsperado = 64484.85m, Pago = false },
            new ParticipanteSaldoViewModel { Nome = "Edileia de Faria Silva", PercentualRelativo = 5.34m, SaldoEmConta = 11.12m, AportadoNoConcurso = 10m, PremioConcursoAnterior = 1.12m, PremioEsperado = 640242.42m, Pago = true }
        };
    }
}
