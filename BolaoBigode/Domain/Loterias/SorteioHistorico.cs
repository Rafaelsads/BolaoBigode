using System;
using System.Collections.Generic;

namespace BolaoBigode.Domain.Loterias
{
    /// <summary>Resultado oficial de um sorteio, usado nas estatísticas de geração.</summary>
    /// <param name="Sequencia">Posição cronológica do concurso no histórico (1 = mais antigo).</param>
    /// <param name="Extracao">1, ou 2 para o segundo sorteio da Dupla Sena.</param>
    /// <param name="Dezenas">Dezenas na ordem informada (no Jogo dos Animais a ordem importa).</param>
    public record SorteioHistorico(
        int Sequencia,
        int Extracao,
        IReadOnlyList<int> Dezenas,
        int? NumeroConcurso,
        DateOnly? Data);
}
