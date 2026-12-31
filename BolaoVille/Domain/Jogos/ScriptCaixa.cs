using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Domain.Jogos
{
    /// <summary>
    /// Script colado no console do navegador, na página de apostas do site da
    /// Caixa, que inclui os jogos no carrinho: clica nas dezenas (ids #n01..#n60)
    /// e no botão #colocarnocarrinho. Alterar nomes ou a ordem dos cliques
    /// quebra a automação no site da Caixa.
    /// </summary>
    public static class ScriptCaixa
    {
        /// <summary>
        /// Os jogos têm quantidades de dezenas diferentes (ex.: favoritos de 15 com
        /// gerados de 16 na Lotofácil). O script não muda a quantidade escolhida no
        /// site da Caixa: as telas avisam para conferir o carrinho.
        /// </summary>
        public static bool QuantidadesDiferentes(IEnumerable<string> jogos) =>
            jogos.Select(j => j.Split(',').Length).Distinct().Count() > 1;

        /// <param name="jogos">Jogos no formato "1,5,12,...".</param>
        public static string Montar(IReadOnlyCollection<string> jogos, int timeCoracao = 0, int diaDeSorte = 0)
        {
            ArgumentNullException.ThrowIfNull(jogos);

            return string.Join("\n",
                "function gravarJogo(myStr) {",
                "    var strArray = myStr.split(\",\");",
                "    for (var i = 0; i < strArray.length; i++) {",
                "        let num = strArray[i];",
                "        if (num > 9)",
                "            $('#n' + num).click();",
                "        else",
                "            $('#n0' + num).click();",
                "    }",
                "",
                "    $(\"#colocarnocarrinho\").click();",
                "}",
                "",
                $"let arrayNumeros = \"{string.Join("|", jogos.Select(j => j.Trim()))}\".split(\"|\");",
                "",
                $"let timeCoracao = {timeCoracao};",
                $"let diaDeSorte = {diaDeSorte};",
                "let tempoEspera = 1000;",
                "",
                "let usarJogoDe = 0;",
                $"let usarJogoAte = {jogos.Count};",
                "let posJogo = -1;",
                "",
                "function verificaPares(elemento) {",
                "    posJogo++;",
                "    if (usarJogoAte > 0 && (posJogo > usarJogoAte || usarJogoDe > posJogo)) {",
                "        return false;",
                "    }",
                "    tempoEspera += 500;",
                "    setTimeout(function () { gravarJogo(elemento); }, tempoEspera);",
                "}",
                "",
                "arrayNumeros.forEach(verificaPares);");
        }
    }
}
