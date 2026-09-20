using System.Collections.Generic;

namespace BolaoBigode.ViewModels
{
    /// <summary>
    /// Dados exibidos no painel inicial.
    /// Antes a view trazia dezenas de linhas de dados fixos no HTML.
    /// </summary>
    public class DashboardViewModel
    {
        public string TituloConcurso { get; set; }

        public IReadOnlyList<IndicadorViewModel> Indicadores { get; set; } = new List<IndicadorViewModel>();

        /// <summary>Série do gráfico (derivada dos participantes, top 10 por prêmio esperado).</summary>
        public IReadOnlyList<SerieViewModel> SeriesPremioEsperado { get; set; } = new List<SerieViewModel>();

        public IReadOnlyList<ParticipanteSaldoViewModel> Participantes { get; set; } = new List<ParticipanteSaldoViewModel>();

        public decimal TotalAportado => Soma(p => p.AportadoNoConcurso);

        public decimal TotalPremioEsperado => Soma(p => p.PremioEsperado);

        public decimal TotalSaldoEmConta => Soma(p => p.SaldoEmConta);

        public int TotalParticipantes => Participantes.Count;

        public int TotalAdimplentes
        {
            get
            {
                var total = 0;
                foreach (var participante in Participantes)
                {
                    if (participante.Pago)
                    {
                        total++;
                    }
                }

                return total;
            }
        }

        private decimal Soma(System.Func<ParticipanteSaldoViewModel, decimal> seletor)
        {
            var total = 0m;
            foreach (var participante in Participantes)
            {
                total += seletor(participante);
            }

            return total;
        }
    }

    /// <summary>Cartão de indicador (KPI) do painel.</summary>
    public class IndicadorViewModel
    {
        public string Rotulo { get; set; }

        public string Valor { get; set; }

        public string Detalhe { get; set; }

        public string Icone { get; set; }

        public IndicadorTom Tom { get; set; } = IndicadorTom.Neutro;
    }

    public enum IndicadorTom
    {
        Neutro,
        Positivo,
        Atencao,
        Destaque
    }

    /// <summary>Ponto de uma série do gráfico.</summary>
    public class SerieViewModel
    {
        public string Rotulo { get; set; }

        public decimal Valor { get; set; }

        public int Aportantes { get; set; }
    }

    /// <summary>Linha da tabela de saldo dos participantes.</summary>
    public class ParticipanteSaldoViewModel
    {
        public string Nome { get; set; }

        public decimal PercentualRelativo { get; set; }

        public decimal SaldoEmConta { get; set; }

        public decimal AportadoNoConcurso { get; set; }

        public decimal PremioConcursoAnterior { get; set; }

        public decimal PremioEsperado { get; set; }

        public bool Pago { get; set; }
    }
}
