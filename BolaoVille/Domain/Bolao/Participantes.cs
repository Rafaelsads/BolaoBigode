using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Domain.Bolao
{
    /// <summary>Concurso de que o participante fez parte.</summary>
    public record ConcursoDoParticipante(string Id, string Titulo, DateOnly? DataSorteio);

    /// <summary>Participante com o resumo da participação nos concursos (tela da administração).</summary>
    public class ResumoParticipante
    {
        public int Id { get; init; }

        public string Nome { get; init; }

        /// <summary>Forma usada para reconhecer a mesma pessoa: minúsculas, sem acentos e com espaços simples.</summary>
        public string NomeNormalizado { get; init; }

        /// <summary>Concursos com aposta, PIX ou lançamento na carteira, do mais recente para o mais antigo.</summary>
        public IReadOnlyList<ConcursoDoParticipante> Concursos { get; init; } = Array.Empty<ConcursoDoParticipante>();

        /// <summary>Dinheiro novo (PIX e avulso) somado em todos os concursos.</summary>
        public decimal Apostado { get; init; }

        /// <summary>Tem lançamentos na carteira (só os concursos a partir da carteira geram lançamentos).</summary>
        public bool TemCarteira { get; init; }

        public decimal SaldoCarteira { get; init; }

        /// <summary>Cadastro do administrador: isento do limite de aporte por concurso (cláusula 3).</summary>
        public bool Administrador { get; init; }
    }

    /// <summary>Dois cadastros que aparecem no mesmo concurso: não podem ser unificados.</summary>
    public record ConcursoEmComum(ResumoParticipante Um, ResumoParticipante Outro, ConcursoDoParticipante Concurso);

    /// <summary>
    /// Cadastros que podem ser da mesma pessoa, por exemplo o nome cortado no
    /// extrato (a Caixa corta o nome do pagador) e o nome completo.
    /// </summary>
    /// <param name="Cadastros">O primeiro é o proposto para ficar com tudo (o administrador pode escolher outro).</param>
    /// <param name="NoMesmoConcurso">Pares do grupo que estão em um mesmo concurso, o que impede a unificação.</param>
    public record GrupoDeCadastros(IReadOnlyList<ResumoParticipante> Cadastros, IReadOnlyList<ConcursoEmComum> NoMesmoConcurso)
    {
        /// <summary>
        /// Entra no "Unificar todos": um par sem concurso em comum, unificado no
        /// nome proposto. Grupos de três ou mais pedem a escolha de quem juntar
        /// (costuma haver cotas divididas ou outra pessoa com o mesmo começo de nome).
        /// </summary>
        public bool UnificaDeUmaVez => Cadastros.Count == 2 && NoMesmoConcurso.Count == 0;

        /// <summary>Monta o grupo na ordem informada (o primeiro é o proposto para ficar).</summary>
        public static GrupoDeCadastros De(IEnumerable<ResumoParticipante> cadastros)
        {
            var lista = cadastros.ToList();
            var conflitos = new List<ConcursoEmComum>();

            for (var i = 0; i < lista.Count; i++)
            {
                for (var j = i + 1; j < lista.Count; j++)
                {
                    var comum = lista[i].Concursos.FirstOrDefault(c => lista[j].Concursos.Any(o => o.Id == c.Id));

                    if (comum != null)
                    {
                        conflitos.Add(new ConcursoEmComum(lista[i], lista[j], comum));
                    }
                }
            }

            return new GrupoDeCadastros(lista, conflitos);
        }
    }
}
