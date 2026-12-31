using BolaoVille.Domain;
using BolaoVille.Domain.Jogos;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Data
{
    /// <summary>Resultado do cadastro de jogos favoritos.</summary>
    /// <param name="JaCadastrados">Jogos ignorados: já eram favoritos ou vieram repetidos na mesma lista.</param>
    public record ResultadoFavoritos(int Adicionados, int JaCadastrados);

    /// <summary>Jogos favoritos de cada modalidade, para enviar junto com os jogos gerados.</summary>
    public interface IJogoFavoritoRepository
    {
        /// <summary>Os favoritos da modalidade, na ordem em que foram cadastrados.</summary>
        IReadOnlyList<JogoFavorito> Listar(TipoConcurso loteria);

        /// <summary>Quantos favoritos cada modalidade tem (as sem favoritos ficam de fora).</summary>
        IReadOnlyDictionary<TipoConcurso, int> ContarPorLoteria();

        /// <summary>Acrescenta os jogos, sem repetir os que já são favoritos (a ordem das dezenas não importa).</summary>
        /// <param name="jogos">Jogos já validados, no formato "1,5,12,...".</param>
        /// <exception cref="InvalidOperationException">Passaria de <see cref="JogoFavoritoRepository.MaximoPorLoteria"/> (mensagem para o usuário).</exception>
        ResultadoFavoritos Adicionar(TipoConcurso loteria, IReadOnlyList<string> jogos);

        /// <summary>Exclui um favorito e o devolve; <c>null</c> se ele não existe mais.</summary>
        JogoFavorito Excluir(long id);

        /// <summary>Exclui todos os favoritos da modalidade; devolve quantos eram.</summary>
        int ExcluirTodos(TipoConcurso loteria);
    }

    public class JogoFavoritoRepository : IJogoFavoritoRepository
    {
        /// <summary>
        /// Os favoritos vão todos juntos a cada envio: o limite evita guardar uma
        /// lista enorme por engano.
        /// </summary>
        public const int MaximoPorLoteria = 1000;

        private readonly BolaoDbContext _db;

        public JogoFavoritoRepository(BolaoDbContext db)
        {
            _db = db;
        }

        public IReadOnlyList<JogoFavorito> Listar(TipoConcurso loteria) =>
            _db.JogosFavoritos.AsNoTracking()
                .Where(f => f.Loteria == loteria)
                .OrderBy(f => f.Id)
                .AsEnumerable()
                .Select(ParaDominio)
                .ToList();

        public IReadOnlyDictionary<TipoConcurso, int> ContarPorLoteria() =>
            _db.JogosFavoritos
                .GroupBy(f => f.Loteria)
                .Select(g => new { Loteria = g.Key, Quantidade = g.Count() })
                .ToDictionary(g => g.Loteria, g => g.Quantidade);

        public ResultadoFavoritos Adicionar(TipoConcurso loteria, IReadOnlyList<string> jogos)
        {
            ArgumentNullException.ThrowIfNull(jogos);

            // O índice único (loteria, dezenas) barra jogo repetido mesmo com dois
            // envios ao mesmo tempo; quem perder a corrida relê a lista e tenta de novo.
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return AdicionarUmaVez(loteria, jogos);
                }
                catch (DbUpdateException ex) when (tentativa < 3 && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    _db.ChangeTracker.Clear();
                }
            }
        }

        private ResultadoFavoritos AdicionarUmaVez(TipoConcurso loteria, IReadOnlyList<string> jogos)
        {
            var cadastrados = Listar(loteria).Select(f => f.Texto).ToHashSet();
            var agora = DateTime.UtcNow;
            var novos = new List<JogoFavoritoEntidade>();

            foreach (var jogo in jogos)
            {
                var dezenas = ListaNumeros.Ler(jogo).OrderBy(d => d).ToArray();

                if (cadastrados.Add(CombinacaoHelper.ObterChave(dezenas)))
                {
                    novos.Add(new JogoFavoritoEntidade { Loteria = loteria, Dezenas = dezenas, CriadoEm = agora });
                }
            }

            if (cadastrados.Count > MaximoPorLoteria)
            {
                throw new InvalidOperationException(
                    $"Cada loteria guarda até {MaximoPorLoteria.ToString("N0", Brasil.Cultura)} jogos favoritos; " +
                    $"com estes, a {CatalogoLoterias.NomeDe(loteria)} ficaria com {cadastrados.Count.ToString("N0", Brasil.Cultura)}.");
            }

            _db.JogosFavoritos.AddRange(novos);
            _db.SaveChanges();

            return new ResultadoFavoritos(novos.Count, jogos.Count - novos.Count);
        }

        public JogoFavorito Excluir(long id)
        {
            var favorito = _db.JogosFavoritos.AsNoTracking().FirstOrDefault(f => f.Id == id);

            // Outra aba pode ter excluído o mesmo jogo entre a leitura e a exclusão.
            return favorito != null && _db.JogosFavoritos.Where(f => f.Id == id).ExecuteDelete() > 0
                ? ParaDominio(favorito)
                : null;
        }

        public int ExcluirTodos(TipoConcurso loteria) =>
            _db.JogosFavoritos.Where(f => f.Loteria == loteria).ExecuteDelete();

        private static JogoFavorito ParaDominio(JogoFavoritoEntidade f) => new(f.Id, f.Loteria, f.Dezenas);
    }
}
