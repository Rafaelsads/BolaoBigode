namespace BolaoBigode.Models
{
    public class JogoLotoFacil : JogosCaixa, IJogosCaixa
    {
        public JogoLotoFacil() : base()
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 15;
            QuantidadeDezenasRepetidasSemPremio = 4;
            DezenaMaximaPossivel = 25;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 20;
        }
    }

}
