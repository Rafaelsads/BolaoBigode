using BolaoVille.Domain.Jogos;

namespace BolaoVille.Tests;

/// <summary>Script que inclui os jogos no carrinho do site da Caixa.</summary>
public class ScriptCaixaTests
{
    // Texto idêntico ao usado na tela de geração antes de o script virar classe:
    // o site da Caixa depende dos ids e da ordem dos cliques.
    private const string Esperado = """
        function gravarJogo(myStr) {
            var strArray = myStr.split(",");
            for (var i = 0; i < strArray.length; i++) {
                let num = strArray[i];
                if (num > 9)
                    $('#n' + num).click();
                else
                    $('#n0' + num).click();
            }

            $("#colocarnocarrinho").click();
        }

        let arrayNumeros = "1,2,3,4,5,6|10,20,30,40,50,60".split("|");

        let timeCoracao = 7;
        let diaDeSorte = 3;
        let tempoEspera = 1000;

        let usarJogoDe = 0;
        let usarJogoAte = 2;
        let posJogo = -1;

        function verificaPares(elemento) {
            posJogo++;
            if (usarJogoAte > 0 && (posJogo > usarJogoAte || usarJogoDe > posJogo)) {
                return false;
            }
            tempoEspera += 500;
            setTimeout(function () { gravarJogo(elemento); }, tempoEspera);
        }

        arrayNumeros.forEach(verificaPares);
        """;

    [Fact]
    public void Monta_o_script_com_os_jogos_e_a_quantidade()
    {
        var script = ScriptCaixa.Montar(new[] { "1,2,3,4,5,6", "10,20,30,40,50,60" }, timeCoracao: 7, diaDeSorte: 3);

        Assert.Equal(Esperado.ReplaceLineEndings("\n"), script);
    }

    [Fact]
    public void Sem_time_e_dia_de_sorte_usa_zero()
    {
        var script = ScriptCaixa.Montar(new[] { "5,15,25,35,45" });

        Assert.Contains("let arrayNumeros = \"5,15,25,35,45\".split(\"|\");", script);
        Assert.Contains("let timeCoracao = 0;", script);
        Assert.Contains("let diaDeSorte = 0;", script);
        Assert.Contains("let usarJogoAte = 1;", script);
    }
}
