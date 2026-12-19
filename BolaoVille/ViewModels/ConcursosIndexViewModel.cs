using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.ViewModels
{
    /// <summary>Lista pública de concursos, com filtros por modalidade, situação e ano do sorteio.</summary>
    public class ConcursosIndexViewModel
    {
        /// <summary>Concursos que passam nos filtros, do sorteio mais recente para o mais antigo.</summary>
        public IReadOnlyList<Concurso> Concursos { get; init; } = Array.Empty<Concurso>();

        /// <summary>Quantos concursos existem, sem os filtros.</summary>
        public int Total { get; init; }

        public TipoConcurso? Loteria { get; init; }

        public SituacaoConcurso? Situacao { get; init; }

        public int? Ano { get; init; }

        /// <summary>Modalidades com algum concurso, em ordem alfabética (opções do filtro).</summary>
        public IReadOnlyList<TipoConcurso> Modalidades { get; init; } = Array.Empty<TipoConcurso>();

        /// <summary>Anos com sorteio, do mais recente para o mais antigo (opções do filtro).</summary>
        public IReadOnlyList<int> Anos { get; init; } = Array.Empty<int>();

        public bool Filtrado => Loteria.HasValue || Situacao.HasValue || Ano.HasValue;

        /// <param name="todos">Todos os concursos, na ordem de exibição.</param>
        public static ConcursosIndexViewModel Criar(IReadOnlyList<Concurso> todos, TipoConcurso? loteria, SituacaoConcurso? situacao, int? ano)
        {
            ArgumentNullException.ThrowIfNull(todos);

            return new ConcursosIndexViewModel
            {
                Concursos = todos
                    .Where(c => loteria == null || c.Loteria == loteria)
                    .Where(c => situacao == null || c.Situacao == situacao)
                    .Where(c => ano == null || c.DataSorteio?.Year == ano)
                    .ToList(),
                Total = todos.Count,
                Loteria = loteria,
                Situacao = situacao,
                Ano = ano,
                Modalidades = todos.Select(c => c.Loteria).Distinct()
                    .OrderBy(NomeDaModalidade, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true))
                    .ToList(),
                Anos = todos.Where(c => c.DataSorteio.HasValue).Select(c => c.DataSorteio.Value.Year).Distinct()
                    .OrderByDescending(a => a).ToList()
            };
        }

        public static string NomeDaModalidade(TipoConcurso tipo) =>
            CatalogoLoterias.Existe(tipo) ? CatalogoLoterias.Obter(tipo).Nome : tipo.ToString();

        public static string NomeDaSituacao(SituacaoConcurso situacao) => situacao switch
        {
            SituacaoConcurso.Arrecadando => "Arrecadando",
            SituacaoConcurso.Apostado => "Aguardando o sorteio",
            _ => "Encerrado"
        };
    }
}
