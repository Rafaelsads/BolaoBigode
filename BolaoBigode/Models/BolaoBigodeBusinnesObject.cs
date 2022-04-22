using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BolaoBigode.Models
{
    public class BolaoBigodeBusinnesObject
    {
        private string _localArquivos
        {
            get
            {
                string path = Path.Combine(Environment.CurrentDirectory, @"JogosAnteriores\");
                return path;
            }
        }


        public int IntervaloScriptExecucao { get; set; }
        public List<int> NumerosIgnorarJogo;
        public List<string> MensagensTeste;
        public List<int> NumerosUsarNoJogo;
        public int ConsiderarDe;
        public int ConsiderarAte;
        private int _quantidadeDezenasJogoMinimoNumerosEscolher;
        private int _quantidadeDezenasRepetidasSemPremio;
        private int _dezenaMaximaPossivel;
        private int _randNumeroAleadorioDe;
        private int _randNumeroAleadorioAte;
        public BolaoBigodeBusinnesObject()
        {
            JogosDaSorte = new List<string>();
            JogosSimilares = new List<string>();
            NumerosUsarNoJogo = new List<int>();
            ConsiderarDe = 1;
            ConsiderarAte = 100;
        }

        public void CheckConjuntoJogos()
        {
            var jogos = GetCarrinhoAtual("JogosConcurso2790EmCarrinho.txt");
            RetiraJogosComBaixaProbabilidadePorSemelhanca(jogos);

        }

        public void CarregarMega(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 100, int totalJogosEnviar = 100)
        {
            this.TotalJogosEnviar = totalJogosEnviar;
            NumerosIgnorarJogo = string.IsNullOrEmpty(numerosUltimoSorteio) ? new List<int>() : numerosUltimoSorteio.Split(",").Select(s => int.Parse(s)).ToList();
            if (NumerosIgnorarJogo == null)
            {
                NumerosIgnorarJogo = new List<int>();
            }
            ConsiderarAte = considerarAte;
            ConsiderarDe = considerarDe;
            _quantidadeDezenasJogoMinimoNumerosEscolher = 6;
            _quantidadeDezenasRepetidasSemPremio = 4;
            IntervaloScriptExecucao = 300;
            _dezenaMaximaPossivel = 59;
            _randNumeroAleadorioDe = 1;
            _randNumeroAleadorioAte = 59;
            NumerosBolaoMega();
        }

        public void CarregarDuplaSena(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 100, int totalJogosEnviar = 100)
        {
            NumerosIgnorarJogo = string.IsNullOrEmpty(numerosUltimoSorteio) ? new List<int>() : numerosUltimoSorteio.Split(",").Select(s => int.Parse(s)).ToList();
            if (NumerosIgnorarJogo == null)
            {
                NumerosIgnorarJogo = new List<int>();
            }
            this.TotalJogosEnviar = totalJogosEnviar;
            ConsiderarAte = considerarAte;
            ConsiderarDe = considerarDe;
            _quantidadeDezenasJogoMinimoNumerosEscolher = 6;
            _quantidadeDezenasRepetidasSemPremio = 3;
            IntervaloScriptExecucao = 300;
            _dezenaMaximaPossivel = 50;
            _randNumeroAleadorioDe = 1;
            _randNumeroAleadorioAte = 50;
            NumerosDuplaSena();
        }

        public void CarregarTimeMania(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 500, int totalJogosEnviar = 200, string numerosUltimoUsar = "")
        {
            NumerosIgnorarJogo = string.IsNullOrEmpty(numerosUltimoSorteio) ? new List<int>() : numerosUltimoSorteio.Split(",").Select(s => int.Parse(s)).ToList();
            NumerosUsarNoJogo = string.IsNullOrEmpty(numerosUltimoUsar) ? new List<int>() : numerosUltimoUsar.Split(",").Select(s => int.Parse(s)).ToList();
            if (NumerosIgnorarJogo == null)
            {
                NumerosIgnorarJogo = new List<int>();
            }
            if (NumerosUsarNoJogo == null)
            {
                NumerosUsarNoJogo = new List<int>();
            }

            this.TotalJogosEnviar = totalJogosEnviar;
            ConsiderarAte = considerarAte;
            ConsiderarDe = considerarDe;
            _quantidadeDezenasJogoMinimoNumerosEscolher = 10;
            _quantidadeDezenasRepetidasSemPremio = 5;
            IntervaloScriptExecucao = 300;
            _dezenaMaximaPossivel = 80;
            _randNumeroAleadorioDe = 1;
            _randNumeroAleadorioAte = 80;
            NumerosTimeMania();
            TesteVerificacaoResultado();
        }

        private void TesteVerificacaoResultado()
        {
            MensagensTeste = new List<string>();
            foreach (var sEmVerificacao in JogosDaSorte)
            {
                var numeroVerificar = sEmVerificacao.Split(',').Select(Int32.Parse).ToList();
                foreach (var sCheck in JogosDaSorte.Where(w => w != sEmVerificacao))
                {
                    var numerosCheck = sCheck.Split(',').Select(Int32.Parse).ToList();
                    if(numerosCheck.Where(w => numeroVerificar.Contains(w)).Count() > _quantidadeDezenasRepetidasSemPremio)
                    {
                        MensagensTeste.Add($"Jogos {sEmVerificacao} e {sCheck} contém mais de {_quantidadeDezenasRepetidasSemPremio} repetidos");
                    }
                }
            }
        }

        public void CarregarLotoFacil(string numerosUltimoSorteio = "", int considerarDe = 1, int considerarAte = 100, int totalJogosEnviar = 100)
        {
            this.TotalJogosEnviar = totalJogosEnviar;
            NumerosIgnorarJogo = string.IsNullOrEmpty(numerosUltimoSorteio) ? new List<int>() : numerosUltimoSorteio.Split(",").Select(s => int.Parse(s)).ToList();
            if (NumerosIgnorarJogo == null)
            {
                NumerosIgnorarJogo = new List<int>();
            }
            ConsiderarAte = considerarAte;
            ConsiderarDe = considerarDe;
            _quantidadeDezenasJogoMinimoNumerosEscolher = 15;
            _quantidadeDezenasRepetidasSemPremio = 4;
            _dezenaMaximaPossivel = 25;
            IntervaloScriptExecucao = 1000;
            _randNumeroAleadorioDe = 1;
            _randNumeroAleadorioAte = 20;
            NumerosBolaoLoteFacil();
        }


        public void NumerosBolaoMega()
        {
            var historicoSorteios = GetHistoricoDeSorteiosMegaSena("MegaSena.txt");
            NumerosBolaoMegaEDuplaSena(historicoSorteios);
        }

        public void NumerosDuplaSena()
        {
            var historicoSorteios = GetHistoricoDeSorteiosMegaSena("DuplaSenaSorteio1.txt");
            var historicoSorteios2 = GetHistoricoDeSorteiosMegaSena("DuplaSenaSorteio2.txt");
            List<string> historicoSorteios3 = new List<string>();
            for (var i = ConsiderarDe; i <= ConsiderarAte; i++)
            {
                historicoSorteios3.Add(historicoSorteios[i]);
                historicoSorteios3.Add(historicoSorteios2[i]);
            }

            NumerosBolaoMegaEDuplaSena(historicoSorteios3);
        }

        private void NumerosTimeMania()
        {
            var historicoSorteios = GetHistoricoDeSorteiosMegaSena("TimeMania.txt");

            NumerosBolaoTimeMania(historicoSorteios);
        }

        public void NumerosBolaoMegaEDuplaSena(List<string> historicoSorteios)
        {
            #region
            var list = new List<int>();
            var ultimoResultados = new List<string>();

            for (var j = ConsiderarDe; j <= ConsiderarAte; j++)
                ultimoResultados.Add(historicoSorteios[j]);

            #endregion

            var listJogos = new List<string>();
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();
                var numerosRand = new List<int>();
                var numerosJogoAlternado = new List<int>();

                Random randNum = new Random();
                while (numerosRand.Count() < _quantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    numerosRand.Add(randNum.Next(1, 20));
                    numerosRand = numerosRand.Distinct().ToList();
                }

                for (var pos = 0; pos < _quantidadeDezenasJogoMinimoNumerosEscolher; pos++)
                {
                    if (pos < numeros.Count())
                    {
                        numerosJogoAlternado.Add(AchaNumeroPremiado(numeros[pos], numerosRand[pos]));
                    }
                }

                numerosJogoAlternado = CompletarJogo(numerosJogoAlternado);


                if (numerosJogoAlternado.Count() == _quantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    var jogo = string.Empty;
                    for (var nn = 0; nn < _quantidadeDezenasJogoMinimoNumerosEscolher; nn++)
                    {
                        jogo += numerosJogoAlternado[nn].ToString();
                        if (_quantidadeDezenasJogoMinimoNumerosEscolher - 1 > nn)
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
                .Where(w => !NumerosIgnorarJogo.Contains(w))
                .Where(w => NumerosUsarNoJogo.Count() == 0 || NumerosUsarNoJogo.Contains(w))
                .Distinct().OrderBy(o => o).ToList();

            numerosJogoAlternado = numerosJogoAlternado.Distinct().OrderBy(o => o).ToList();

            while (numerosJogoAlternado.Count() < _quantidadeDezenasJogoMinimoNumerosEscolher)
            {
                randNum = new Random();
                var numRL = randNum.Next(_randNumeroAleadorioDe, _randNumeroAleadorioAte);
                if (!numerosJogoAlternado.Contains(numRL)
                    && !NumerosIgnorarJogo.Contains(numRL)
                    && NumerosUsarNoJogo.Count() == 0 || NumerosUsarNoJogo.Contains(numRL)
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

            for (var j = ConsiderarDe; j <= ConsiderarAte; j++)
                ultimoResultados.Add(historicoSorteios[j]);

            #endregion

            var listJogos = new List<string>();
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();
                var numerosRand = new List<int>();
                var numerosJogoAlternado = new List<int>();
                Random randNum = new Random();

                while (numerosRand.Count() < _quantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    numerosRand.Add(randNum.Next(1, 20));
                    numerosRand = numerosRand.Distinct().ToList();
                }

                for (var pos = 0; pos < _quantidadeDezenasJogoMinimoNumerosEscolher; pos++)
                {
                    if (pos < numeros.Count())
                    {
                        numerosJogoAlternado.Add(AchaNumeroPremiado(numeros[pos], numerosRand[pos]));
                    }
                }

                numerosJogoAlternado = CompletarJogo(numerosJogoAlternado);

                if (numerosJogoAlternado.Count() == _quantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    var jogo = string.Empty;
                    for (var nn = 0; nn < _quantidadeDezenasJogoMinimoNumerosEscolher; nn++)
                    {
                        jogo += numerosJogoAlternado[nn].ToString();
                        if (_quantidadeDezenasJogoMinimoNumerosEscolher - 1 > nn)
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
            var historicoSorteios = GetHistoricoDeSorteiosLoteFacil("UltimosJogosLotoFacil.txt");
            for (var j = ConsiderarDe; j <= ConsiderarAte; j++)
                ultimoResultados.Add(historicoSorteios[j]);

            #endregion

            var listJogos = new List<string>();
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();
                var numerosRand = new List<int>();
                var numerosJogoAlternado = new List<int>();
                Random randNum = new Random();

                while (numerosRand.Count() < _quantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    // regras
                    numerosRand.Add(randNum.Next(1, 20));
                    numerosRand = numerosRand.Distinct().ToList();
                }

                for (var pos = 0; pos < _quantidadeDezenasJogoMinimoNumerosEscolher; pos++)
                    numerosJogoAlternado.Add(AchaNumeroPremiado(numeros[pos], numerosRand[pos]));

                numerosJogoAlternado = CompletarJogo(numerosJogoAlternado);

                if (numerosJogoAlternado.Count() == _quantidadeDezenasJogoMinimoNumerosEscolher)
                {
                    var jogo = string.Empty;
                    for (var nn = 0; nn < _quantidadeDezenasJogoMinimoNumerosEscolher; nn++)
                    {
                        jogo += numerosJogoAlternado[nn].ToString();
                        if (_quantidadeDezenasJogoMinimoNumerosEscolher - 1 > nn)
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

        public List<string> JogosDaSorte;

        public string JogosDaSorteStringPipe
        {
            get
            {
                return string.Join("|", JogosDaSorte.Take(TotalJogosEnviar));
            }
        }

        public int TotalJogosEnviar { get; set; }

        public int TimeManiaTimeInio { get; set; }

        public List<string> JogosSimilares;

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
                var maximoParImpartTotais = (_quantidadeDezenasJogoMinimoNumerosEscolher - 1);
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
                        totalNumerosRepetidos > _quantidadeDezenasRepetidasSemPremio
                    )
                    {
                        jogosSimilares.Add(checkS);
                        jogosSimilares.Add(stringEmAnalise);
                    }

                }
            }

            JogosSimilares = jogosSimilares;
            JogosDaSorte = jogos.Where(s => !jogosSimilares.Contains(s)).ToList();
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

            if (numero > _dezenaMaximaPossivel)
            {
                return numero / 2 + 1;
            }

            if (numero <= 1)
            {
                numero = (numero * -1) + (DateTime.Now.Second / 2);
            }

            if (NumerosIgnorarJogo.Contains(numero))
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
                    if (nn >= _dezenaMaximaPossivel)
                    {
                        numero = _dezenaMaximaPossivel;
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

        /// <summary>
        /// Retorna o histório de sorteios na ordem inversa da data do sorteio.
        /// </summary>
        /// <returns></returns>
        public List<string> GetHistoricoDeSorteiosMegaSena(string arquivo)
        {

            var ultimoResultados = System.IO.File.ReadAllLines(_localArquivos + arquivo);
            return ultimoResultados.ToList();
        }
        public List<string> GetCarrinhoAtual(string arquivo)
        {
            var ultimoResultados = System.IO.File.ReadAllLines(_localArquivos + arquivo);
            return ultimoResultados.ToList();
        }
        public List<string> GetHistoricoDeSorteiosLoteFacil(string arquivo)
        {
            var ultimoResultados = System.IO.File.ReadAllLines(_localArquivos + arquivo);
            return ultimoResultados.ToList();
        }

        public bool UltimosSorteios(string jogo)
        {

            var ultimoResultados = GetHistoricoDeSorteiosMegaSena("MegaSena.txt");

            if (ultimoResultados.Contains(jogo))
            {
                return false;
            }
            return true;
        }
    }

}
