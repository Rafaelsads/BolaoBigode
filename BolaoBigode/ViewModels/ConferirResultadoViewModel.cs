using BolaoBigode.Data;
using BolaoBigode.Domain.Bolao;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Bolao;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace BolaoBigode.ViewModels
{
    /// <summary>
    /// Tela "Conferir resultado": os concursos do bolão que já têm jogos e
    /// resultado, com os jogos conferidos e os prêmios ganhos.
    /// </summary>
    public class ConferirResultadoViewModel
    {
        /// <summary>Concursos conferidos, do sorteio mais recente para o mais antigo.</summary>
        public IReadOnlyList<ConcursoViewModel> Conferidos { get; init; } = new List<ConcursoViewModel>();

        /// <summary>Concurso exibido; <c>null</c> quando nenhum concurso foi conferido ainda.</summary>
        public ConcursoViewModel Selecionado { get; init; }

        /// <summary>
        /// Confere os concursos que têm jogos e resultado (o digitado ou, sem ele,
        /// o oficial pelo nº do concurso) e seleciona o pedido em
        /// <paramref name="id"/> ou, sem ele, o mais recente.
        /// </summary>
        /// <param name="concursos">Do sorteio mais recente para o mais antigo.</param>
        /// <returns><c>null</c> quando <paramref name="id"/> não é de um concurso conferido.</returns>
        public static ConferirResultadoViewModel Criar(IEnumerable<Concurso> concursos, string id, ConcursoService servico, IResultadosOficiais resultados)
        {
            var candidatos = concursos
                .Where(c => c.Jogos.Count > 0
                    && CatalogoLoterias.Existe(c.Loteria)
                    && CatalogoLoterias.Obter(c.Loteria).PermiteConferencia)
                .ToList();

            // Uma consulta por loteria, e não uma por concurso.
            var oficiais = candidatos
                .Where(c => string.IsNullOrWhiteSpace(c.Resultado) && c.NumeroConcurso.HasValue)
                .GroupBy(c => c.Loteria)
                .ToDictionary(g => g.Key, g => resultados.ObterConcursos(g.Key, g.Select(c => c.NumeroConcurso.Value).ToList()));

            var conferidos = candidatos
                .Select(c => ConcursoViewModel.CriarComOficial(c, servico, OficialDe(c, oficiais)))
                .Where(c => c.Conferencia != null)
                .ToList();

            var selecionado = string.IsNullOrEmpty(id)
                ? conferidos.FirstOrDefault()
                : conferidos.Find(c => c.Concurso.Id == id);

            if (!string.IsNullOrEmpty(id) && selecionado == null)
            {
                return null;
            }

            return new ConferirResultadoViewModel { Conferidos = conferidos, Selecionado = selecionado };
        }

        private static ConcursoOficial OficialDe(Concurso concurso, Dictionary<TipoConcurso, IReadOnlyDictionary<int, ConcursoOficial>> oficiais) =>
            concurso.NumeroConcurso.HasValue && oficiais.TryGetValue(concurso.Loteria, out var daLoteria)
                ? daLoteria.GetValueOrDefault(concurso.NumeroConcurso.Value)
                : null;
    }

    /// <summary>View model da tela de conversão da string colada do site da Caixa.</summary>
    public class TransformarStringViewModel
    {
        [Display(Name = "Jogos no formato da Caixa")]
        [Required(ErrorMessage = "Cole os jogos copiados do site da Caixa.")]
        public string Jogos { get; set; }

        /// <summary>Saída da conversão; <c>null</c> antes do primeiro envio.</summary>
        public string Resultado { get; set; }

        public IReadOnlyList<string> JogosConvertidos { get; set; } = new List<string>();

        public bool Processado => Resultado != null;
    }
}
