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

        public dynamic TituloPagina
        {
            get
            {
                if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.TimeMania)
                {
                    return "Time Mania";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.MegaSena)
                {
                    return "Mega Sena";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DuplaSena)
                {
                    return "Dupla Sena";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.LotoFacil)
                {
                    return "Loto Fácil";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DiaDeSorte)
                {
                    return "Dia de Sorte";
                }
                return "Não definido";
            }
        }

        public BolaoBigodeBusinnesObject(IJogosCaixa jogoCaixa)
        {
            _jogosRepository = new JogosRepository();
            CarregarJogo(jogoCaixa);
        }

        public void CarregarJogo(IJogosCaixa jogoCaixa)
        {
            JogosCaixa = GetNew(jogoCaixa);
            JogosCaixa.NumerosIgnorarJogo = string.IsNullOrEmpty(jogoCaixa.NumerosIgnorarJogoView) ? new List<int>() : jogoCaixa.NumerosIgnorarJogoView.Split(",").Select(s => int.Parse(s)).ToList();
            JogosCaixa.NumerosUsarNoJogo = string.IsNullOrEmpty(jogoCaixa.NumerosUsarNoJogoView) ? new List<int>() : jogoCaixa.NumerosUsarNoJogoView.Split(",").Select(s => int.Parse(s)).ToList();
            JogosCaixa.TotalJogosEnviar = jogoCaixa.TotalJogosEnviar ?? 0;
            JogosCaixa.ConsiderarDe = jogoCaixa.ConsiderarDe;
            JogosCaixa.ConsiderarAte = jogoCaixa.ConsiderarAte;
            Start();
        }

        // Transforma o jogo no tipo informado
        private IJogosCaixa GetNew(IJogosCaixa jogoCaixa)
        {
            if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.TimeMania)
            {
                return new JogoTimeMania(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.MegaSena)
            {
                return new JogoMegaSena(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.DuplaSena)
            {
                return new JogoDuplaSena(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.LotoFacil)
            {
                return new JogoLotoFacil(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.DiaDeSorte)
            {
                return new JogoDiaDeSorte(jogoCaixa);
            }
            return jogoCaixa;
        }

        private void Start()
        {
            if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.TimeMania)
            {
                NumerosTimeMania();
            }
            else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.MegaSena)
            {
                NumerosBolaoMega();
            }
            else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DuplaSena)
            {
                NumerosDuplaSena();
            }
            else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.LotoFacil)
            {
                NumerosBolaoLoteFacil();
            }
            else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DiaDeSorte)
            {
                NumerosDuplaSena();
            }
        }

        private void CarregarParametros(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 500, int totalJogosEnviar = 200, string numerosUltimoUsar = "")
        {
            JogosCaixa.NumerosIgnorarJogo = string.IsNullOrEmpty(numerosUltimoSorteio) ? new List<int>() : numerosUltimoSorteio.Split(",").Select(s => int.Parse(s)).ToList();
            JogosCaixa.NumerosUsarNoJogo = string.IsNullOrEmpty(numerosUltimoUsar) ? new List<int>() : numerosUltimoUsar.Split(",").Select(s => int.Parse(s)).ToList();
            JogosCaixa.TotalJogosEnviar = totalJogosEnviar;
            JogosCaixa.ConsiderarAte = considerarAte;
            JogosCaixa.ConsiderarDe = considerarDe;
        }
        public void NumerosBolaoMega()
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);
            NumerosBolaoMegaEDuplaSena(historicoSorteios);
        }

        public void NumerosDuplaSena()
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);
            NumerosBolaoMegaEDuplaSena(historicoSorteios);
        }

        private void NumerosTimeMania()
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);

            NumerosBolaoTimeMania(historicoSorteios);
        }

        public void NumerosBolaoMegaEDuplaSena(List<string> historicoSorteios)
        {
            #region
            var list = new List<int>();
            var ultimoResultados = new List<string>();

            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
            {
                try
                {
                    ultimoResultados.Add(historicoSorteios[j]);
                }
                catch { }
            }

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

            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
            {
                try
                {
                    ultimoResultados.Add(historicoSorteios[j]);
                }
                catch { }
            }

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
            var testeseq = CheckTotalSequequenciaMaxima();
            #region
            var list = new List<int>();
            var ultimoResultados = new List<string>();
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);
            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                try
                {
                    ultimoResultados.Add(historicoSorteios[j]);
                }
                catch { }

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

            var jogosGerados = listJogos.Distinct().ToList();
            RetiraJogosComBaixaProbabilidadePorSemelhanca(jogosGerados);
        }

        private void RetiraJogosComBaixaProbabilidadePorSemelhanca(List<string> jogos)
        {
            List<string> jogosSimilares = new List<string>();
            foreach (var stringEmAnalise in jogos)
            {
                if (string.IsNullOrEmpty(stringEmAnalise))
                {
                    continue;
                }
                var numerosJogoEmAnalise = stringEmAnalise.Split(',').Select(Int32.Parse).ToList();

                int maiorSequenciaDoJogo = AcharMaiorSequenciaJogo(numerosJogoEmAnalise);

                if (maiorSequenciaDoJogo > JogosCaixa.TotalEmSequenciaMaxima)
                {
                    jogosSimilares.Add(stringEmAnalise);
                    continue;
                }
                // fim SEQUENCIA

                // RETIRA jogos com só pares ou só impares                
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
                    if (Math.Abs(par - impar) > JogosCaixa.DiferencaMaximaParImpar)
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

        public Dictionary<int, int> CheckTotalSequequenciaMaxima()
        {
            var dicSequencias = new Dictionary<int, int>();
            for (var i = 0; i < JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher; i++)
            {
                dicSequencias.Add(i, 0);
            }
            var ultimoResultados = new List<string>();
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);
            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                try
                {
                    ultimoResultados.Add(historicoSorteios[j]);
                }
                catch { }

            List<string> jogosSimilares = new List<string>();
            foreach (var checkS in ultimoResultados)
            {
                var numerosJogoVerificar = checkS.Split(',').Select(Int32.Parse).ToList();

                int maiorSequenciaDoJogo = AcharMaiorSequenciaJogo(numerosJogoVerificar);

                var valor = dicSequencias.Select(s => s).Where(w => w.Key == maiorSequenciaDoJogo).Select(s => s.Value).First();
                dicSequencias.Remove(maiorSequenciaDoJogo);
                dicSequencias.Add(maiorSequenciaDoJogo, valor + 1);
            }
            return dicSequencias;
        }

        private int AcharMaiorSequenciaJogo(List<int> numerosJogoVerificar)
        {
            var totalSequencia = 1;
            var nseqAnterior = 0;
            var maiorSequenciaDoJogo = 0;
            foreach (var nseq in numerosJogoVerificar.OrderBy(o => o))
            {
                if (nseqAnterior + 1 == nseq && nseq != 1)
                {
                    totalSequencia++;
                }
                else
                {
                    if (totalSequencia > maiorSequenciaDoJogo)
                    {
                        maiorSequenciaDoJogo = totalSequencia;
                    }
                    totalSequencia = 1;
                }

                nseqAnterior = nseq;
            }
            return maiorSequenciaDoJogo;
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

            if (numero > JogosCaixa.DezenaMaximaPossivel)
            {
                return JogosCaixa.DezenaMaximaPossivel;
            }

            return numero;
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

        public bool UltimosSorteios(string jogo)
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);

            if (historicoSorteios.Contains(jogo))
            {
                return false;
            }
            return true;
        }
    }

}
