using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Domain.Loterias
{
    /// <summary>Catálogo estático das modalidades suportadas.</summary>
    public static class CatalogoLoterias
    {
        private static readonly IReadOnlyDictionary<TipoConcurso, Loteria> Loterias =
            new[]
            {
                new Loteria(TipoConcurso.MegaSena, "Mega-Sena", "mega-sena", "bi-dice-5",
                    dezenaMinima: 1, dezenaMaxima: 60, dezenasSorteadas: 6, dezenasPorAposta: 6,
                    faixasPremiadas: new[] { 4, 5, 6 },
                    arquivosHistorico: new[] { "MegaSena.txt" },
                    codigoApi: "megasena"),

                new Loteria(TipoConcurso.LotoFacil, "Lotofácil", "lotofacil", "bi-grid-3x3",
                    dezenaMinima: 1, dezenaMaxima: 25, dezenasSorteadas: 15, dezenasPorAposta: 15,
                    faixasPremiadas: new[] { 11, 12, 13, 14, 15 },
                    arquivosHistorico: new[] { "LotoFacil.txt" },
                    codigoApi: "lotofacil"),

                new Loteria(TipoConcurso.Quina, "Quina", "quina", "bi-dice-3",
                    dezenaMinima: 1, dezenaMaxima: 80, dezenasSorteadas: 5, dezenasPorAposta: 5,
                    faixasPremiadas: new[] { 2, 3, 4, 5 },
                    arquivosHistorico: new[] { "Quina.txt" },
                    codigoApi: "quina"),

                new Loteria(TipoConcurso.DuplaSena, "Dupla Sena", "dupla-sena", "bi-dice-2",
                    dezenaMinima: 1, dezenaMaxima: 50, dezenasSorteadas: 6, dezenasPorAposta: 6,
                    faixasPremiadas: new[] { 3, 4, 5, 6 },
                    arquivosHistorico: new[] { "DuplaSenaSorteio1.txt", "DuplaSenaSorteio2.txt" },
                    codigoApi: "duplasena"),

                new Loteria(TipoConcurso.DiaDeSorte, "Dia de Sorte", "dia-de-sorte", "bi-calendar-heart",
                    dezenaMinima: 1, dezenaMaxima: 31, dezenasSorteadas: 7, dezenasPorAposta: 7,
                    faixasPremiadas: new[] { 4, 5, 6, 7 },
                    arquivosHistorico: new[] { "DiaDeSorte.txt" },
                    codigoApi: "diadesorte"),

                new Loteria(TipoConcurso.TimeMania, "Timemania", "timemania", "bi-people",
                    dezenaMinima: 1, dezenaMaxima: 80, dezenasSorteadas: 7, dezenasPorAposta: 10,
                    faixasPremiadas: new[] { 3, 4, 5, 6, 7 },
                    arquivosHistorico: new[] { "TimeMania.txt" },
                    codigoApi: "timemania"),

                // Jogo dos Animais: dígitos de 0 a 9; não participa da conferência e
                // não é publicado pela Caixa (histórico por arquivo e digitação).
                new Loteria(TipoConcurso.JogoDosAnimais, "Jogo dos Animais", "jogo-dos-animais", "bi-piggy-bank",
                    dezenaMinima: 0, dezenaMaxima: 9, dezenasSorteadas: 4, dezenasPorAposta: 4,
                    faixasPremiadas: Array.Empty<int>(),
                    arquivosHistorico: new[] { "JogoDosAnimais.txt" })
            }.ToDictionary(l => l.Tipo);

        /// <summary>Modalidades na ordem de exibição do menu.</summary>
        public static IReadOnlyList<Loteria> Todas { get; } = new[]
        {
            TipoConcurso.MegaSena,
            TipoConcurso.LotoFacil,
            TipoConcurso.Quina,
            TipoConcurso.DuplaSena,
            TipoConcurso.DiaDeSorte,
            TipoConcurso.TimeMania,
            TipoConcurso.JogoDosAnimais
        }.Select(t => Loterias[t]).ToList();

        public static Loteria Obter(TipoConcurso tipo) =>
            Loterias.TryGetValue(tipo, out var loteria)
                ? loteria
                : throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Modalidade não suportada.");

        public static bool Existe(TipoConcurso tipo) => Loterias.ContainsKey(tipo);

        /// <summary>A modalidade; <c>null</c> quando ela não existe no catálogo.</summary>
        public static Loteria ObterOuNulo(TipoConcurso tipo) => Loterias.GetValueOrDefault(tipo);

        /// <summary>Nome da modalidade ("Mega-Sena"); o do código quando ela não existe no catálogo.</summary>
        public static string NomeDe(TipoConcurso tipo) => ObterOuNulo(tipo)?.Nome ?? tipo.ToString();

        /// <summary>Se os jogos da modalidade são conferidos com o resultado (o Jogo dos Animais não é).</summary>
        public static bool PermiteConferencia(TipoConcurso tipo) => ObterOuNulo(tipo)?.PermiteConferencia == true;

        /// <summary>Classes CSS das cores da modalidade; vazio quando ela não existe no catálogo.</summary>
        public static string ClasseCss(TipoConcurso tipo) =>
            Loterias.TryGetValue(tipo, out var loteria) ? loteria.ClasseCss : string.Empty;
    }
}
