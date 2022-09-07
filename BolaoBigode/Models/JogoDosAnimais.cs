namespace BolaoBigode.Models
{
    /*let jogos = "";
const collection = document.getElementsByClassName("yesc");
for(let i = 0; i < collection.length; i = i + 1 ) {

    let jogo = collection[i].innerHTML;
    jogo = `${jogo.charAt(0)},${jogo.charAt(1)},${jogo.charAt(2)},${jogo.charAt(3)}`;
    jogos += jogo + "\n";    
}
console.log(jogos);*/
    public class JogoDosAnimais : JogosCaixa, IJogosCaixa
    {
        public JogoDosAnimais(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 4;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 4;

            // COMO 14 é o prêmio relevante para não existir jogos repetidos, então excluí só os de 14 repetidos.
            QuantidadeDezenasRepetidasSemPremio = 4;
            DezenaMaximaPossivel = 9;
            RandNumeroAleadorioDe = 0;
            RandNumeroAleadorioAte = 9;
            
            DiferencaMaximaParImpar = 4;
            QuantidadeDezenasSorteadasEmConcurso = 4;
        }
    }

}
