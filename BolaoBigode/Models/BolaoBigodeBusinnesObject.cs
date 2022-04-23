using BolaoBigode.Models.Repository;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BolaoBigode.Models
{
    public class BolaoBigodeBusinnesObject
    {

        public IJogosCaixa JogosCaixa { get; set; }
        private JogosRepository _jogosRepository { get; set; }

        public string LocalArquivos
        {
            get
            {
                string path = Path.Combine(Environment.CurrentDirectory, @"JogosAnteriores\");
                return path;
            }
        }
        public BolaoBigodeBusinnesObject()
        {
            _jogosRepository = new JogosRepository();
        }

        public void CarregarMega(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 100, int totalJogosEnviar = 100)
        {
            JogosCaixa = new JogoMegaSena();
            CarregarParametros(numerosUltimoSorteio, considerarDe, considerarAte, totalJogosEnviar);
            NumerosBolaoMega();
        }

        public void CarregarDuplaSena(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 100, int totalJogosEnviar = 100)
        {
            JogosCaixa = new JogoDuplaSena();
            CarregarParametros(numerosUltimoSorteio, considerarDe, considerarAte, totalJogosEnviar, null);
            NumerosDuplaSena();
        }

        public void CarregarTimeMania(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 500, int totalJogosEnviar = 200, string numerosUltimoUsar = "")
        {
            JogosCaixa = new JogoTimeMania();
            CarregarParametros(numerosUltimoSorteio, considerarDe, considerarAte, totalJogosEnviar, numerosUltimoUsar);
            NumerosTimeMania();
        }

        public void CarregarLotoFacil(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 100, int totalJogosEnviar = 100)
        {
            JogosCaixa = new JogoLotoFacil();
            CarregarParametros(numerosUltimoSorteio, considerarDe, considerarAte, totalJogosEnviar, null);
            NumerosBolaoLoteFacil();
        }

        private void CarregarParametros(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 500, int totalJogosEnviar = 200, string numerosUltimoUsar = "")
        {
            JogosCaixa.NumerosIgnorarJogo = string.IsNullOrEmpty(numerosUltimoSorteio) ? new List<int>() : numerosUltimoSorteio.Split(",").Select(s => int.Parse(s)).ToList();
            JogosCaixa.NumerosUsarNoJogo = string.IsNullOrEmpty(numerosUltimoUsar) ? new List<int>() : numerosUltimoUsar.Split(",").Select(s => int.Parse(s)).ToList();
            JogosCaixa.TotalJogosEnviar = totalJogosEnviar;
            JogosCaixa.ConsiderarAte = considerarAte;
            JogosCaixa.ConsiderarDe = considerarDe;
        }

        private List<string> TesteVerificacaoResultado()
        {
            var MensagensTeste = new List<string>();
            foreach (var sEmVerificacao in JogosCaixa.JogosDaSorte)
            {
                var numeroVerificar = sEmVerificacao.Split(',').Select(Int32.Parse).ToList();
                foreach (var sCheck in JogosCaixa.JogosDaSorte.Where(w => w != sEmVerificacao))
                {
                    var numerosCheck = sCheck.Split(',').Select(Int32.Parse).ToList();
                    if (numerosCheck.Where(w => numeroVerificar.Contains(w)).Count() > JogosCaixa.QuantidadeDezenasRepetidasSemPremio)
                    {
                        MensagensTeste.Add($"Jogos {sEmVerificacao} e {sCheck} contém mais de {JogosCaixa.QuantidadeDezenasRepetidasSemPremio} repetidos");
                    }
                }
            }
            return MensagensTeste;
        }
        public void NumerosBolaoMega()
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo("MegaSena.txt");
            NumerosBolaoMegaEDuplaSena(historicoSorteios);
        }

        public void NumerosDuplaSena()
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo("DuplaSenaSorteio1.txt");
            var historicoSorteios2 = _jogosRepository.GetListaItensPorArquivo("DuplaSenaSorteio2.txt");
            List<string> historicoSorteios3 = new List<string>();
            for (var i = JogosCaixa.ConsiderarDe; i <= JogosCaixa.ConsiderarAte; i++)
            {
                historicoSorteios3.Add(historicoSorteios[i]);
                historicoSorteios3.Add(historicoSorteios2[i]);
            }

            NumerosBolaoMegaEDuplaSena(historicoSorteios3);
        }

        private void NumerosTimeMania()
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo("TimeMania.txt");

            NumerosBolaoTimeMania(historicoSorteios);
        }

        public void NumerosBolaoMegaEDuplaSena(List<string> historicoSorteios)
        {
            #region
            var list = new List<int>();
            var ultimoResultados = new List<string>();

            for (var j = JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                ultimoResultados.Add(historicoSorteios[j]);

            #endregion

            var listJogos = new List<string>();
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();
                var numerosRand = new List<int>();
                var numerosJogoAlternado = new List<int>();

                Random randNum = new Random();
                while (numerosRand.Count() < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    numerosRand.Add(randNum.Next(1, 20));
                    numerosRand = numerosRand.Distinct().ToList();
                }

                for (var pos = 0; pos < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher; pos++)
                {
                    if (pos < numeros.Count())
                    {
                        numerosJogoAlternado.Add(AchaNumeroPremiado(numeros[pos], numerosRand[pos]));
                    }
                }

                numerosJogoAlternado = CompletarJogo(numerosJogoAlternado);


                if (numerosJogoAlternado.Count() == JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    var jogo = string.Empty;
                    for (var nn = 0; nn < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher; nn++)
                    {
                        jogo += numerosJogoAlternado[nn].ToString();
                        if (JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher - 1 > nn)
                            jogo += ",";
                    }

                    if (UltimosSorteios(jogo))
                    {
                        listJogos.Add(jogo);
                    }
                }
            }

            var jogosGerados = listJogos.Distinct().OrderBy(o => o).ToList();
            RetiraJogosComBaixaProbabilidadePorSemelhanca(jogosGerados);
        }

        private List<int> CompletarJogo(List<int> numerosJogoAlternado)
        {
            Random randNum = new Random();

            numerosJogoAlternado = numerosJogoAlternado
                .Where(w => !JogosCaixa.NumerosIgnorarJogo.Contains(w))
                .Where(w => JogosCaixa.NumerosUsarNoJogo.Count() == 0 || JogosCaixa.NumerosUsarNoJogo.Contains(w))
                .Distinct().OrderBy(o => o).ToList();

            numerosJogoAlternado = numerosJogoAlternado.Distinct().OrderBy(o => o).ToList();

            while (numerosJogoAlternado.Count() < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher)
            {
                randNum = new Random();
                var numRL = randNum.Next(JogosCaixa.RandNumeroAleadorioDe, JogosCaixa.RandNumeroAleadorioAte);
                if (!numerosJogoAlternado.Contains(numRL)
                    && !JogosCaixa.NumerosIgnorarJogo.Contains(numRL)
                    && JogosCaixa.NumerosUsarNoJogo.Count() == 0 || JogosCaixa.NumerosUsarNoJogo.Contains(numRL)
                    )
                {
                    numerosJogoAlternado.Add(numRL);
                }
            }

            numerosJogoAlternado = numerosJogoAlternado.Distinct().OrderBy(o => o).ToList();
            return numerosJogoAlternado;
        }

        public void NumerosBolaoTimeMania(List<string> historicoSorteios)
        {
            #region
            var list = new List<int>();
            var ultimoResultados = new List<string>();

            for (var j = JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                ultimoResultados.Add(historicoSorteios[j]);

            #endregion

            var listJogos = new List<string>();
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();
                var numerosRand = new List<int>();
                var numerosJogoAlternado = new List<int>();
                Random randNum = new Random();

                while (numerosRand.Count() < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    numerosRand.Add(randNum.Next(1, 20));
                    numerosRand = numerosRand.Distinct().ToList();
                }

                for (var pos = 0; pos < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher; pos++)
                {
                    if (pos < numeros.Count())
                    {
                        numerosJogoAlternado.Add(AchaNumeroPremiado(numeros[pos], numerosRand[pos]));
                    }
                }

                numerosJogoAlternado = CompletarJogo(numerosJogoAlternado);

                if (numerosJogoAlternado.Count() == JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    var jogo = string.Empty;
                    for (var nn = 0; nn < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher; nn++)
                    {
                        jogo += numerosJogoAlternado[nn].ToString();
                        if (JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher - 1 > nn)
                            jogo += ",";
                    }

                    if (UltimosSorteios(jogo))
                    {
                        listJogos.Add(jogo);
                    }
                }
            }

            var jogosGerados = listJogos.Distinct().ToList();
            RetiraJogosComBaixaProbabilidadePorSemelhanca(jogosGerados);
        }

        public void NumerosBolaoLoteFacil()
        {
            #region
            var list = new List<int>();
            var ultimoResultados = new List<string>();
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo("UltimosJogosLotoFacil.txt");
            for (var j = JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                ultimoResultados.Add(historicoSorteios[j]);

            #endregion

            var listJogos = new List<string>();
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();
                var numerosRand = new List<int>();
                var numerosJogoAlternado = new List<int>();
                Random randNum = new Random();

                while (numerosRand.Count() < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    // regras
                    numerosRand.Add(randNum.Next(1, 20));
                    numerosRand = numerosRand.Distinct().ToList();
                }

                for (var pos = 0; pos < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher; pos++)
                    numerosJogoAlternado.Add(AchaNumeroPremiado(numeros[pos], numerosRand[pos]));

                numerosJogoAlternado = CompletarJogo(numerosJogoAlternado);

                if (numerosJogoAlternado.Count() == JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    var jogo = string.Empty;
                    for (var nn = 0; nn < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher; nn++)
                    {
                        jogo += numerosJogoAlternado[nn].ToString();
                        if (JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher - 1 > nn)
                            jogo += ",";
                    }

                    if (UltimosSorteios(jogo))
                    {
                        listJogos.Add(jogo);
                    }
                }
            }

            var jogosGerados = listJogos.Distinct().OrderBy(o => o).ToList();
            RetiraJogosComBaixaProbabilidadePorSemelhanca(jogosGerados);
        }

        private void RetiraJogosComBaixaProbabilidadePorSemelhanca(List<string> jogos)
        {
            List<string> jogosSimilares = new List<string>();
            foreach (var stringEmAnalise in jogos)
            {
                var numerosJogoEmAnalise = stringEmAnalise.Split(',').Select(Int32.Parse).ToList();

                // retira jogos com números em sequencia
                var totalSequencia = 0;
                var nseqAnterior = 0;
                foreach (var nseq in numerosJogoEmAnalise.OrderBy(o => o))
                {
                    if (nseqAnterior + 1 == nseq && nseq != 1)
                    {
                        totalSequencia++;
                    }

                    nseqAnterior = nseq;
                }

                if (totalSequencia > 3)
                {
                    jogosSimilares.Add(stringEmAnalise);
                    continue;
                }
                // fim SEQUENCIA

                // RETIRA jogos com só pares ou só impares
                var maximoParImpartTotais = (JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher - 1);
                foreach (var checkS in jogos)
                {
                    if (jogosSimilares.Contains(checkS) || stringEmAnalise == checkS)
                    {
                        continue;
                    }

                    var numerosJogoVerificar = checkS.Split(',').Select(Int32.Parse).ToList();

                    var par = 0;
                    var impar = 0;
                    foreach (var n in numerosJogoVerificar)
                    {
                        if (n % 2 == 0)
                        {
                            par++;
                        }
                        else
                        {
                            impar++;
                        }
                    }

                    // maioria de número pares 'ou exclusivo' maioria de impar
                    if (par > maximoParImpartTotais || impar > maximoParImpartTotais)
                    {
                        jogosSimilares.Add(checkS);
                        continue;
                    }
                    // FIM RETIRAR PAR IMPAR

                    numerosJogoVerificar.AddRange(numerosJogoEmAnalise);
                    // se nos 2 conjustos tenho 6 números, um distinct irá retornar lenth 12 se não houver repetição.
                    // quero evitar 3 repetidos 
                    // O objetivo é que dois ou mais jogos não contenham a repetição de uma quadra.
                    var totNumeros = numerosJogoVerificar.Count();
                    var totNumerosUnicos = numerosJogoVerificar.Distinct().Count();
                    var totalNumerosRepetidos = (totNumeros - totNumerosUnicos);
                    if (
                        // no caso da sena pode ter no máximo 2 numeros iguais em cada jogo
                        totalNumerosRepetidos > JogosCaixa.QuantidadeDezenasRepetidasSemPremio
                    )
                    {
                        jogosSimilares.Add(checkS);
                        jogosSimilares.Add(stringEmAnalise);
                    }

                }
            }

            JogosCaixa.JogosSimilares = jogosSimilares;
            JogosCaixa.JogosDaSorte = jogos.Where(s => !jogosSimilares.Contains(s)).ToList();
        }

        public int AchaNumeroPremiado(int numero, int regra)
        {
            switch (regra)
            {
                case 1:
                    numero = numero - 1;
                    break;
                case 2:
                    numero = numero - 2;
                    break;
                case 3:
                    numero = numero - 3;
                    break;
                case 4:
                    numero = numero - 4;
                    break;
                case 5:
                    numero = numero - 5;
                    break;
                case 6:
                    numero = numero + 1;
                    break;
                case 7:
                    numero = numero + 2;
                    break;
                case 8:
                    numero = numero + 3;
                    break;
                case 9:
                    numero = numero + 4;
                    break;
                case 10:
                    numero = numero + 5;
                    break;
                case 11:
                    numero = numero + 6;
                    break;
                case 12:
                    numero = numero / 2 + 3;
                    break;
                case 13:
                    numero = numero / 2 - 3;
                    break;
                case 14:
                    numero = numero / 2 + 7;
                    break;
                case 15:
                    numero = numero * 2 - 11;
                    break;
                case 16:
                    numero = numero / 2 + 3;
                    break;
                case 17:
                    numero = numero - 7;
                    break;
                case 18:
                    numero = numero * 5 / 3;
                    break;
                case 19:
                    numero = numero * 5 / 4;
                    break;
                case 20:
                    numero = numero;
                    break;
                default:
                    numero = int.Parse(DateTime.Now.Millisecond.ToString().Substring(0, 2));
                    break;
            }

            if (numero > JogosCaixa.DezenaMaximaPossivel)
            {
                return numero / 2 + 1;
            }

            if (numero <= 1)
            {
                numero = (numero * -1) + (DateTime.Now.Second / 2);
            }

            if (JogosCaixa.NumerosIgnorarJogo.Contains(numero))
            {
                if (numero < 7)
                {
                    numero = numero + regra;
                    if (numero <= 1)
                    {
                        numero = (numero * -1) + (DateTime.Now.Second / 2);
                    }
                }
                else
                {
                    var nn = numero + regra / 2;
                    if (nn >= JogosCaixa.DezenaMaximaPossivel)
                    {
                        numero = JogosCaixa.DezenaMaximaPossivel;
                    }
                    else
                    {
                        numero = nn;
                    }
                }
            }

            if (numero < 1)
            {
                numero = 1;
            }
            return numero;
        }

      
        public bool UltimosSorteios(string jogo)
        {

            var ultimoResultados = _jogosRepository.GetListaItensPorArquivo("MegaSena.txt");

            if (ultimoResultados.Contains(jogo))
            {
                return false;
            }
            return true;
        }
    }

}
