using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public interface IJogosCaixa
    {
        int TotalJogosEnviar { get; set; }

        int TimeManiaTimeInio { get; set; }

        List<string> JogosSimilares { get; set; }

        int IntervaloScriptExecucao { get; set; }

        List<int> NumerosIgnorarJogo { get; set; }
        List<int> NumerosUsarNoJogo { get; set; }

        List<string> MensagensTeste { get; set; }

        int ConsiderarDe { get; set; }
        int ConsiderarAte { get; set; }
        int QuantidadeDezenasJogoMinimoNumerosEscolher { get; set; }
        int QuantidadeDezenasRepetidasSemPremio { get; set; }
        int DezenaMaximaPossivel { get; set; }
        int RandNumeroAleadorioDe { get; set; }
        int RandNumeroAleadorioAte { get; set; }
        List<string> JogosDaSorte { get; set; }

        string JogosDaSorteStringPipe { get; }
    }
}