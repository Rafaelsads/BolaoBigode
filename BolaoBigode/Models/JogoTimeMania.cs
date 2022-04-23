namespace BolaoBigode.Models
{
    public class JogoTimeMania : JogosCaixa, IJogosCaixa
    {
        public JogoTimeMania() : base()
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 10;
            QuantidadeDezenasRepetidasSemPremio = 5;            
            DezenaMaximaPossivel = 80;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 80;
        }
    }

}
