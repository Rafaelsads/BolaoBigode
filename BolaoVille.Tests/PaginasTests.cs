using BolaoVille.Domain;
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace BolaoVille.Tests;

/// <summary>
/// O site inteiro em memória, com o banco temporário dos testes e dados de
/// exemplo: cada página pública e de administração tem que abrir. Pega erro
/// de tela (view quebrada, consulta que falha) antes da publicação.
/// </summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public sealed class PaginasTests : IDisposable
{
    private const string SenhaAdmin = "senha-dos-testes";
    private const string Aberto = "mega-da-virada";
    private const string Encerrado = "quina-de-natal";

    /// <summary>A mesma pessoa em dois cadastros: o nome cortado no extrato e o completo.</summary>
    private const string EvaCortada = "Eva Exemplo de Sou";
    private const string EvaCompleta = "Eva Exemplo de Souza";

    /// <summary>CPF completo (000.000.000-00): a chave PIX só aparece mascarada.</summary>
    private static readonly Regex CpfCompleto = new(@"\b\d{3}\.\d{3}\.\d{3}-\d{2}\b");

    private static readonly Regex TokenAntiforgery = new("<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");

    private readonly PostgresFixture _banco;
    private readonly SiteDeTeste _site;
    private readonly string _comprovante;
    private readonly int _ana;

    public PaginasTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
        (_comprovante, _ana) = Semear();
        _site = new SiteDeTeste(banco.Conexao, SenhaAdmin);
    }

    public void Dispose() => _site.Dispose();

    private sealed record Pagina(string Endereco, string? DeveMostrar = null);

    private static IEnumerable<Pagina> PaginasPublicas() => new Pagina[]
    {
        new("/", "Mega da Virada"),
        new("/Concursos", "Quina de Natal"),
        new($"/Concursos/Detalhe/{Aberto}", "Carla Modelo"),
        new($"/Concursos/Detalhe/{Encerrado}", "Bruno Teste"),
        new($"/Concursos/Planilha/{Aberto}", "Davi Avulso"),
        new($"/Concursos/Planilha/{Encerrado}", "Bruno Teste"),
        new("/planilha", "Mega da Virada"),
        new($"/planilha/{Encerrado}", "Quina de Natal"),
        new("/Ferramentas/ConferirResultado"),
        new($"/Ferramentas/ConferirResultado/{Encerrado}", "Quina de Natal"),
        new("/participante/Ana%20Exemplo", "Quina de Natal"),
        new("/participante", "Nome do participante"),
        new("/participante?nome=exemplo", EvaCompleta),
        new("/Home/Contrato", "Valor enviado = valor apostado"),
        new("/Home/Regras", "Registrar meu aceite"),
        new("/Home/Privacy", "Seus direitos"),
        new("/Admin/Entrar"),
        new("/saude", "ok"),
    }.Concat(CatalogoLoterias.Todas.Select(l => new Pagina($"/Resultados?loteria={l.Tipo}")));

    private IEnumerable<Pagina> PaginasAdmin() => new Pagina[]
    {
        new("/Admin", "Quina de Natal"),
        new("/Admin/Novo"),
        new($"/Admin/Editar/{Aberto}", "Davi Avulso"),
        new($"/Admin/Editar/{Encerrado}", "Bruno Teste"),
        new($"/Admin/VincularParticipantes/{Aberto}", "Bruno Teste"),
        new($"/Admin/VincularParticipantes/{Encerrado}", "já foi lançado nas carteiras"),
        new("/Carteiras", "Importar PIX do extrato"),
        new("/Participantes", "Eva Exemplo de Sou"),
        new($"/Participantes/Editar/{_ana}", "Ana Exemplo"),
        new($"/Carteiras/Participante/{_ana}", "Ana Exemplo"),
        new("/Alteracoes", "Prêmio lançado nas carteiras"),
        new($"/Alteracoes?concurso={Aberto}", "Participantes vinculados"),
        new("/Ferramentas/TransformarString"),
        new("/Participantes/Aceites", "Nenhum aceite ainda"),
    }
    .Concat(CatalogoLoterias.Todas.Select(l => new Pagina($"/Admin/Historico?loteria={l.Tipo}")))
    .Concat(CatalogoLoterias.Todas.Select(l => new Pagina($"/Favoritos?loteria={l.Tipo}", $"Cadastrar favoritos da {l.Nome}")))
    .Concat(CatalogoLoterias.Todas
        .Select(l => new Pagina($"/Jogos/Gerar?TipoConcurso={(int)l.Tipo}")));

    [Fact]
    public async Task Paginas_publicas_abrem_sem_login()
    {
        using var cliente = NovoCliente();
        var falhas = new List<string>();

        foreach (var pagina in PaginasPublicas())
        {
            var html = await Abrir(cliente, pagina, falhas);

            if (html != null && CpfCompleto.IsMatch(html))
            {
                falhas.Add($"{pagina.Endereco}: mostra um CPF completo");
            }
        }

        // O PDF do comprovante é público (link na página do concurso).
        var endereco = $"/Concursos/Comprovante/{Encerrado}?arquivo={Uri.EscapeDataString(_comprovante)}";
        using var pdf = await cliente.GetAsync(endereco);

        if (pdf.StatusCode != HttpStatusCode.OK || pdf.Content.Headers.ContentType?.MediaType != "application/pdf")
        {
            falhas.Add($"{endereco}: {(int)pdf.StatusCode} {pdf.Content.Headers.ContentType}");
        }

        Assert.True(falhas.Count == 0, Relatorio(falhas));
    }

    [Fact]
    public async Task Paginas_da_administracao_pedem_login()
    {
        using var cliente = NovoCliente();
        var falhas = new List<string>();

        foreach (var pagina in PaginasAdmin())
        {
            using var resposta = await cliente.GetAsync(pagina.Endereco);
            var destino = resposta.Headers.Location?.OriginalString ?? string.Empty;

            if (resposta.StatusCode != HttpStatusCode.Redirect || !destino.Contains("/Admin/Entrar"))
            {
                falhas.Add($"{pagina.Endereco}: {(int)resposta.StatusCode} {resposta.StatusCode} sem pedir a senha");
            }
        }

        Assert.True(falhas.Count == 0, Relatorio(falhas));
    }

    [Fact]
    public async Task Paginas_da_administracao_abrem_depois_do_login()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);
        var falhas = new List<string>();

        foreach (var pagina in PaginasAdmin())
        {
            await Abrir(cliente, pagina, falhas);
        }

        Assert.True(falhas.Count == 0, Relatorio(falhas));
    }

    [Fact]
    public async Task Participantes_renomear_para_nome_existente_pede_confirmacao_e_unifica()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);
        var cadastros = Participantes(r => r.Listar());
        var cortada = cadastros.Single(p => p.Nome == EvaCortada).Id;
        var completa = cadastros.Single(p => p.Nome == EvaCompleta).Id;

        using (var renomear = await Enviar(cliente, "/Participantes/Renomear", new List<KeyValuePair<string, string>>
        {
            new("id", $"{cortada}"),
            new("nome", EvaCompleta)
        }))
        {
            Assert.Equal($"/Participantes/Editar/{cortada}#sugestao", renomear.Headers.Location?.OriginalString);
        }

        var sugestao = await cliente.GetStringAsync($"/Participantes/Editar/{cortada}");
        Assert.Contains($"O nome {EvaCompleta} já é de outro participante", sugestao);
        Assert.Equal(cadastros.Count, Participantes(r => r.Listar()).Count);

        // Sem nenhum cadastro marcado para juntar: nada muda.
        using (var nenhum = await Enviar(cliente, "/Participantes/Unificar", new List<KeyValuePair<string, string>>
            {
                new("manterId", $"{completa}"),
                new("ids", $"{completa}")
            }))
        {
            Assert.Equal("/Participantes#duplicados", nenhum.Headers.Location?.OriginalString);
        }

        Assert.Contains("marque os cadastros da mesma pessoa", await cliente.GetStringAsync("/Participantes"));
        Assert.Equal(cadastros.Count, Participantes(r => r.Listar()).Count);

        using (var unificar = await Enviar(cliente, "/Participantes/Unificar", new List<KeyValuePair<string, string>>
            {
                new("manterId", $"{completa}"),
                new("ids", $"{completa}"),
                new("ids", $"{cortada}")
            }))
        {
            Assert.Equal($"/Participantes#p{completa}", unificar.Headers.Location?.OriginalString);
        }

        var depois = await cliente.GetStringAsync("/Participantes");
        Assert.Contains($"Cadastros unificados: 1 aposta, 1 PIX e 2 lançamentos da carteira de {EvaCortada} passaram para {EvaCompleta}.", depois);
        Assert.Contains("Nenhum duplicado encontrado", depois);
        Assert.DoesNotContain(Participantes(r => r.Listar()), p => p.Id == cortada);

        // A unificação feita pelo site fica no registro de alterações.
        var registro = await cliente.GetStringAsync("/Alteracoes");
        Assert.Contains("Cadastros unificados", registro);
        Assert.Contains($"1 cadastro juntado a {EvaCompleta}: {EvaCortada}.", registro);
    }

    [Fact]
    public async Task Participantes_unificar_todos_junta_os_pares_de_uma_vez()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);
        var cadastros = Participantes(r => r.Listar());
        var cortada = cadastros.Single(p => p.Nome == EvaCortada).Id;
        var completa = cadastros.Single(p => p.Nome == EvaCompleta).Id;

        Assert.Contains("Unificar todos", await cliente.GetStringAsync("/Participantes"));

        using (var todos = await Enviar(cliente, "/Participantes/UnificarTodos", new List<KeyValuePair<string, string>>()))
        {
            Assert.Equal("/Participantes#duplicados", todos.Headers.Location?.OriginalString);
        }

        var depois = await cliente.GetStringAsync("/Participantes");
        Assert.Contains($"1 par unificado: {EvaCortada} em {EvaCompleta}.", depois);
        Assert.Contains("Nenhum duplicado encontrado", depois);
        Assert.DoesNotContain("Unificar todos", depois);
        Assert.DoesNotContain(Participantes(r => r.Listar()), p => p.Id == cortada);
        Assert.Contains(Participantes(r => r.Listar()), p => p.Id == completa);

        // Sem mais pares: o botão (de uma tela antiga) não muda nada.
        using (await Enviar(cliente, "/Participantes/UnificarTodos", new List<KeyValuePair<string, string>>()))
        {
        }

        Assert.Contains("Nenhum par para unificar de uma vez.", await cliente.GetStringAsync("/Participantes"));
        Assert.Equal(cadastros.Count - 1, Participantes(r => r.Listar()).Count);
    }

    [Fact]
    public async Task Participantes_agrupar_une_os_cadastros_marcados_mesmo_com_nomes_diferentes()
    {
        // A mesma pessoa com nomes que não são o começo um do outro: não aparecem nos possíveis duplicados.
        _banco.ImportarPix(Apoio.PixUnico("Alesandro S.", 5m), Apoio.PixUnico("Alessandro", 3m),
            Apoio.PixUnico("Alessandro da Silva Santana", 7m));
        var cadastros = Participantes(r => r.Listar());
        int Id(string nome) => cadastros.Single(p => p.Nome == nome).Id;
        var santana = Id("Alessandro da Silva Santana");
        using var cliente = NovoCliente();
        await Entrar(cliente);

        // A lista traz a chave, uma caixa por cadastro (com os concursos dele, para o aviso no modal) e o modal.
        var lista = await cliente.GetStringAsync("/Participantes");
        Assert.Contains("id=\"agruparParticipantes\"", lista);
        Assert.Contains($"id=\"agrupar-{santana}\"", lista);
        Assert.Contains("Confirmar união de cadastros", lista);
        Assert.Contains("name=\"secao\" value=\"todos\"", lista);
        Assert.Contains($"data-bb-concursos=\"[[&quot;{Aberto}&quot;,&quot;Mega da Virada&quot;]", lista);

        using (var unir = await Enviar(cliente, "/Participantes/Unificar", new List<KeyValuePair<string, string>>
            {
                new("secao", "todos"),
                new("manterId", $"{santana}"),
                new("ids", $"{Id("Alesandro S.")}"),
                new("ids", $"{Id("Alessandro")}"),
                new("ids", $"{santana}")
            }))
        {
            Assert.Equal($"/Participantes#p{santana}", unir.Headers.Location?.OriginalString);
        }

        Assert.Contains("passaram para Alessandro da Silva Santana", await cliente.GetStringAsync("/Participantes"));
        Assert.Equal(cadastros.Count - 2, Participantes(r => r.Listar()).Count);
        Assert.Equal(15m, Carteiras(r => r.ObterSaldo(santana)));

        // Dois cadastros no mesmo concurso: nada muda e a tela volta para a lista de todos.
        using (var recusado = await Enviar(cliente, "/Participantes/Unificar", new List<KeyValuePair<string, string>>
            {
                new("secao", "todos"),
                new("manterId", $"{Id("Ana Exemplo")}"),
                new("ids", $"{Id("Ana Exemplo")}"),
                new("ids", $"{Id("Carla Modelo")}")
            }))
        {
            Assert.Equal("/Participantes#todos", recusado.Headers.Location?.OriginalString);
        }

        Assert.Contains("estão no mesmo concurso", await cliente.GetStringAsync("/Participantes"));
        Assert.Equal(cadastros.Count - 2, Participantes(r => r.Listar()).Count);
    }

    [Fact]
    public async Task Prazo_de_reclamacoes_aparece_so_no_concurso_encerrado()
    {
        using var cliente = NovoCliente();

        // Sorteio em 01/12/2026: reclamações até 31/12/2026 (cláusula 14); depois, valores aceitos.
        var acabou = Brasil.Hoje() > new DateOnly(2026, 12, 31);

        var encerrado = await cliente.GetStringAsync($"/Concursos/Detalhe/{Encerrado}");
        Assert.Contains(acabou ? "Valores aceitos" : "Reclamações até 31/12/2026", encerrado);
        Assert.Contains(acabou
            ? "O prazo para reclamações acabou em 31/12/2026: os valores deste concurso estão aceitos"
            : "fale com o administrador até <strong>31/12/2026</strong>", encerrado);
        Assert.Contains("href=\"/Home/Contrato#clausula-14\"", encerrado);

        var planilha = await cliente.GetStringAsync($"/planilha/{Encerrado}");
        Assert.Contains(acabou
            ? "Prazo para reclamações encerrado em 31/12/2026: valores aceitos (cláusula 14 do contrato)."
            : "Reclamações até 31/12/2026 (cláusula 14 do contrato).", planilha);

        foreach (var endereco in new[] { $"/Concursos/Detalhe/{Aberto}", $"/planilha/{Aberto}", "/" })
        {
            var aberto = await cliente.GetStringAsync(endereco);
            Assert.DoesNotContain("Reclamações até", aberto);
            Assert.DoesNotContain("id=\"reclamacoes\"", aberto);
        }
    }

    [Fact]
    public async Task Limite_de_aporte_avisa_quem_passa_e_o_administrador_fica_isento()
    {
        // Cláusula 3: até R$ 400 por participante em cada concurso. Davi passa a ter R$ 450.
        Concursos(r => r.AlterarValorParticipante(Aberto, "Davi Avulso", 450m));
        using var cliente = NovoCliente();
        await Entrar(cliente);

        var editar = Texto(await cliente.GetStringAsync($"/Admin/Editar/{Aberto}"));
        Assert.Contains("1 participante passa do limite de R$ 400,00 por concurso (cláusula 3 do contrato)", editar);
        Assert.Contains("<li>Davi Avulso: R$ 450,00 (R$ 50,00 acima do limite)</li>", editar);

        // Na tela de vincular, o valor sugerido (o saldo) soma com o que a pessoa já tem no concurso (Carla: R$ 6).
        _banco.ImportarPix(Apoio.PixUnico("Carla Modelo", 400m));
        var vincular = Texto(await cliente.GetStringAsync($"/Admin/VincularParticipantes/{Aberto}"));
        Assert.Contains("Com este valor, fica com R$ 406,00 no concurso (R$ 6,00 acima do limite)", vincular);
        Assert.DoesNotContain("Davi Avulso", vincular);   // a carteira dele ficou negativa: não tem saldo para vincular

        // Marcado como administrador, Davi fica isento: o aviso some e os valores não mudam.
        var davi = Participantes(r => r.Listar()).Single(p => p.Nome == "Davi Avulso").Id;
        using (var marcar = await Enviar(cliente, "/Participantes/Administrador", new List<KeyValuePair<string, string>>
        {
            new("id", $"{davi}"),
            new("administrador", "true")
        }))
        {
            Assert.Equal($"/Participantes/Editar/{davi}#limite", marcar.Headers.Location?.OriginalString);
        }

        const string Selo = "title=\"Isento do limite por concurso (cláusula 3)\">Administrador</span>";
        editar = Texto(await cliente.GetStringAsync($"/Admin/Editar/{Aberto}"));
        Assert.DoesNotContain("acima do limite", editar);
        Assert.Contains(Selo, editar);
        Assert.Contains("R$ 450,00", editar);
        Assert.Contains(Selo, await cliente.GetStringAsync("/Participantes"));
        Assert.Contains("Isenção do limite por concurso", await cliente.GetStringAsync("/Alteracoes"));
    }

    [Fact]
    public async Task Fundo_de_reserva_e_distribuido_depois_do_prazo_e_desfeito_antes_do_premio()
    {
        // Sorteio em 01/10/2026: o prazo para reclamações acabou em 31/10/2026.
        const string Outubro = "quina-de-outubro";
        Concursos(r => r.Salvar(new Concurso
        {
            Id = Outubro,
            Titulo = "Quina de Outubro",
            Loteria = TipoConcurso.Quina,
            DataSorteio = new DateOnly(2026, 10, 1),
            Situacao = SituacaoConcurso.Arrecadando,
            ValorPorJogo = 5m
        }));
        _banco.Entrar(Outubro, Pix("Ana Exemplo", 300m, 20), Pix("Bruno Teste", 100m, 21));
        var concurso = Concursos(r => r.Obter(Outubro));
        concurso.Situacao = SituacaoConcurso.Encerrado;
        concurso.Premio = 10_000m;
        concurso.ApostasEfetivadas = 80;
        Concursos(r => r.Salvar(concurso));
        concurso = Concursos(r => r.Obter(Outubro));
        Carteiras(r => r.LancarPremios(Outubro, ConcursoService.CalcularPremios(concurso).ToDictionary(p => p.Nome, p => p.Valor), null));

        using var cliente = NovoCliente();
        await Entrar(cliente);

        var editar = Texto(await cliente.GetStringAsync($"/Admin/Editar/{Outubro}"));
        Assert.Contains("O fundo de reserva deste concurso é de <strong>R$ 1.000,00</strong>", editar);
        Assert.Contains("Sem despesas, ficam <strong>R$ 1.000,00</strong> para 2 participante(s)", editar);

        using (var distribuir = await Enviar(cliente, $"/Carteiras/DistribuirReserva?concursoId={Outubro}", new List<KeyValuePair<string, string>>
        {
            new("despesas", "100,00"),
            new("descricaoDespesas", "Honorários do contador")
        }))
        {
            Assert.Equal($"/Admin/Editar/{Outubro}#fundo-reserva", distribuir.Headers.Location?.OriginalString);
        }

        editar = Texto(await cliente.GetStringAsync($"/Admin/Editar/{Outubro}"));
        Assert.Contains("Fundo de reserva distribuído na carteira de 2 participante(s), total de R$ 900,00.", editar);
        Assert.Contains("Desfazer distribuição", editar);
        var registro = Texto(await cliente.GetStringAsync($"/Alteracoes?concurso={Outubro}"));
        Assert.Contains("Fundo de reserva distribuído", registro);
        Assert.Contains("despesas de R$ 100,00 (Honorários do contador)", registro);
        Assert.Contains("Fundo de reserva", await cliente.GetStringAsync($"/Carteiras/Participante/{_ana}"));

        // O prêmio só pode ser desfeito depois do fundo de reserva.
        using (await Enviar(cliente, $"/Carteiras/DesfazerPremios?concursoId={Outubro}", new List<KeyValuePair<string, string>>()))
        {
        }

        Assert.Contains("Desfaça antes a distribuição do fundo de reserva", await cliente.GetStringAsync($"/Admin/Editar/{Outubro}"));

        using (await Enviar(cliente, $"/Carteiras/DesfazerReserva?concursoId={Outubro}", new List<KeyValuePair<string, string>>()))
        {
        }

        editar = Texto(await cliente.GetStringAsync($"/Admin/Editar/{Outubro}"));
        Assert.Contains("Distribuição do fundo de reserva desfeita: 2 lançamento(s) removido(s) das carteiras.", editar);
        Assert.Contains("Distribuir fundo de reserva", editar);

        // No concurso encerrado em 01/12/2026, o fundo espera o fim do prazo (31/12/2026).
        var natal = Texto(await cliente.GetStringAsync($"/Admin/Editar/{Encerrado}"));
        Assert.Contains(Brasil.Hoje() > new DateOnly(2026, 12, 31)
            ? "Distribuir fundo de reserva"
            : "O fundo de reserva pode ser distribuído a partir de 01/01/2027", natal);
    }

    [Fact]
    public async Task Painel_mostra_o_que_falta_fazer_em_cada_concurso()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);

        var painel = Texto(await cliente.GetStringAsync("/Admin"));
        Assert.Contains("O que falta fazer", painel);

        // Mega da Virada: R$ 32,00 arrecadados e 5 apostas de R$ 6,00 (R$ 30,00); o comprovante tem 2 jogos.
        Assert.Contains("Falta apostar R$ 2,00 do arrecadado (menos que um jogo de R$ 6,00).", painel);
        Assert.Contains("Faltam comprovantes de 3 apostas: 5 apostas efetivadas e 2 nos PDFs enviados.", painel);
        Assert.Contains($"href=\"/Admin/Editar/{Aberto}#comprovantes\"", painel);
        var naFila = Concursos(r => r.Obter(Aberto)).Fila.Count(f => !f.Pago);
        Assert.Contains(naFila == 1 ? "1 jogo da fila ainda não foi pago na Caixa." : $"{naFila} jogos da fila ainda não foram pagos na Caixa.", painel);

        // Quina de Natal: encerrado, com o prêmio já lançado nas carteiras.
        Assert.Contains("Faltam comprovantes de 8 apostas: 10 apostas efetivadas e 2 nos PDFs enviados.", painel);
        Assert.DoesNotContain("lance o pagamento do prêmio", painel);

        // Davi passa a ter R$ 450,00: fica acima do limite de R$ 400,00, e o valor a apostar cresce.
        Concursos(r => r.AlterarValorParticipante(Aberto, "Davi Avulso", 450m));
        painel = Texto(await cliente.GetStringAsync("/Admin"));
        Assert.Contains("1 participante passa do limite de R$ 400,00: Davi Avulso (R$ 50,00 acima).", painel);
        Assert.Contains("Falta apostar R$ 446,00 do arrecadado (dá para 74 jogos de R$ 6,00).", painel);
    }

    [Fact]
    public async Task Planilha_e_concurso_compartilham_o_link_da_planilha_no_whatsapp()
    {
        using var cliente = NovoCliente();
        var link = "href=\"https://wa.me/?text=";
        var planilhaNatal = Uri.EscapeDataString($"http://localhost/planilha/{Encerrado}");

        foreach (var endereco in new[] { $"/planilha/{Encerrado}", $"/Concursos/Planilha/{Encerrado}" })
        {
            var html = await cliente.GetStringAsync(endereco);
            Assert.Contains(link, html);
            Assert.Contains(planilhaNatal, html);
            Assert.Contains("Compartilhar no WhatsApp", html);

            // Só o resumo: nenhum nome de participante vai na mensagem.
            var mensagem = html[html.IndexOf(link, StringComparison.Ordinal)..];
            mensagem = mensagem[..mensagem.IndexOf('"', link.Length)];
            Assert.DoesNotContain("Ana%20Exemplo", mensagem);
            Assert.Contains(Uri.EscapeDataString("3 participante(s)"), mensagem);
        }

        await Entrar(cliente);
        var editar = await cliente.GetStringAsync($"/Admin/Editar/{Aberto}");
        Assert.Contains(link, editar);
        Assert.Contains(Uri.EscapeDataString($"http://localhost/planilha/{Aberto}"), editar);
    }

    [Fact]
    public async Task Copia_dos_dados_pede_login_e_vem_num_zip()
    {
        using var cliente = NovoCliente();

        using (var semLogin = await cliente.GetAsync("/Copia/Baixar"))
        {
            Assert.Equal(HttpStatusCode.Redirect, semLogin.StatusCode);
            Assert.Contains("/Admin/Entrar", semLogin.Headers.Location?.OriginalString);
        }

        await Entrar(cliente);
        Assert.Contains("href=\"/Copia/Baixar\"", await cliente.GetStringAsync("/Admin"));

        using var resposta = await cliente.GetAsync("/Copia/Baixar");
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("application/zip", resposta.Content.Headers.ContentType?.MediaType);
        Assert.Matches(@"-copia-\d{4}-\d{2}-\d{2}-\d{4}\.zip$", resposta.Content.Headers.ContentDisposition?.FileNameStar);

        using var zip = new System.IO.Compression.ZipArchive(await resposta.Content.ReadAsStreamAsync());
        Assert.Contains(zip.Entries, e => e.FullName == "concursos.csv");
        Assert.Contains(zip.Entries, e => e.FullName == $"comprovantes/{Encerrado}/{_comprovante}");
    }

    [Fact]
    public async Task Registro_de_alteracoes_de_concurso_que_nao_existe_nao_abre()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);

        using var resposta = await cliente.GetAsync("/Alteracoes?concurso=nao-existe");

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    [Fact]
    public async Task Pagina_do_participante_mostra_os_concursos_sem_o_saldo_da_carteira()
    {
        using var cliente = NovoCliente();

        // O nome na lista do concurso leva à página da pessoa.
        Assert.Contains("href=\"/participante/Ana%20Exemplo\"", await cliente.GetStringAsync($"/Concursos/Detalhe/{Aberto}"));

        using var resposta = await cliente.GetAsync("/participante/ana%20EXEMPLO");
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("noindex, nofollow", resposta.Headers.GetValues("X-Robots-Tag").Single());
        var html = await resposta.Content.ReadAsStringAsync();
        Assert.Contains("<meta name=\"robots\" content=\"noindex, nofollow\" />", html);

        var texto = Texto(html);
        Assert.Contains("<span>Ana Exemplo</span>", texto);

        // Mega da Virada, em andamento: R$ 14 vinculados (R$ 12 do PIX e R$ 2 do prêmio da Quina), 14 × 85 ÷ 32 = 37,1875% dos R$ 600 milhões.
        Assert.Contains("R$ 223.125.000,00 <span class=\"d-block small text-body-secondary\">estimado</span>", texto);

        // Quina de Natal, encerrado: o prêmio lançado na carteira.
        Assert.Contains("R$ 2,55</span> <span class=\"d-block small text-body-secondary\">creditado na carteira</span>", texto);

        // Totais: R$ 34 apostados e R$ 2,55 de prêmios (o estimado fica de fora). Um valor só por concurso.
        Assert.Contains("<th scope=\"row\">Total</th> <td class=\"text-end\" data-rotulo=\"Valor apostado\">R$ 34,00</td> <td></td> " +
            "<td class=\"text-end\" data-rotulo=\"Prêmios\">R$ 2,55</td>", texto);
        Assert.DoesNotContain("Saldo em conta", texto);

        // Carteira: R$ 2,55 do prêmio menos os R$ 2 vinculados à Mega. Não aparece.
        Assert.Equal(0.55m, Carteiras(r => r.ObterSaldo(_ana)));
        Assert.DoesNotContain("R$ 0,55", texto);
        Assert.DoesNotContain("href=\"/Carteiras", html);
    }

    [Fact]
    public async Task Busca_de_participante_pede_tres_letras_e_vai_direto_ao_nome_certo()
    {
        using var cliente = NovoCliente();
        Assert.Contains("action=\"/participante\"", await cliente.GetStringAsync("/Concursos"));

        using (var curta = await cliente.GetAsync("/participante?nome=an"))
        {
            Assert.Equal("noindex, nofollow", curta.Headers.GetValues("X-Robots-Tag").Single());
            Assert.Contains("Digite pelo menos 3 letras do nome.", Texto(await curta.Content.ReadAsStringAsync()));
        }

        // Mais de um nome: a lista, com o link de cada um.
        var varios = await cliente.GetStringAsync("/participante?nome=exemplo");
        foreach (var nome in new[] { "Ana Exemplo", EvaCortada, EvaCompleta })
        {
            Assert.Contains($"href=\"/participante/{Uri.EscapeDataString(nome)}\"", varios);
        }

        // O nome exato (sem diferença de maiúsculas) ou o único encontrado: direto para a página.
        foreach (var (termo, destino) in new[] { ("ANA exemplo", "/participante/Ana%20Exemplo"), ("brun", "/participante/Bruno%20Teste") })
        {
            using var resposta = await cliente.GetAsync($"/participante?nome={Uri.EscapeDataString(termo)}");
            Assert.Equal(HttpStatusCode.Redirect, resposta.StatusCode);
            Assert.Equal(destino, resposta.Headers.Location?.OriginalString);
        }

        Assert.Contains("Nenhum participante com <strong>xyzw</strong> no nome.", Texto(await cliente.GetStringAsync("/participante?nome=xyzw")));

        // Nome que não existe: 404, com a busca e os nomes parecidos.
        using var inexistente = await cliente.GetAsync("/participante/Ana%20Exempl");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        var html = Texto(await inexistente.Content.ReadAsStringAsync());
        Assert.Contains("Nenhum participante com o nome <strong>Ana Exempl</strong>. Veja os nomes parecidos:", html);
        Assert.Contains("href=\"/participante/Ana%20Exemplo\"", html);
    }

    [Fact]
    public async Task Senha_incorreta_fica_no_registro_e_avisa_na_entrada_seguinte()
    {
        using var cliente = NovoCliente();

        for (var i = 0; i < 2; i++)
        {
            var token = TokenAntiforgery.Match(await cliente.GetStringAsync("/Admin/Entrar"));
            using var errada = await cliente.PostAsync("/Admin/Entrar", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Senha"] = "senha-errada",
                ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
            }));
            Assert.Equal(HttpStatusCode.OK, errada.StatusCode);
            Assert.Contains("Senha incorreta.", await errada.Content.ReadAsStringAsync());
        }

        await Entrar(cliente);
        var painel = Texto(await cliente.GetStringAsync("/Admin"));
        Assert.Contains("2 tentativas de entrar com senha incorreta desde a última entrada", painel);

        var registro = await cliente.GetStringAsync("/Alteracoes");
        Assert.Equal(2, Regex.Matches(registro, "Senha incorreta no login").Count);
        Assert.Contains("Entrada na administração", registro);

        // Na entrada seguinte, o aviso não volta.
        await Entrar(cliente);
        Assert.DoesNotContain("senha incorreta desde a última entrada", Texto(await cliente.GetStringAsync("/Admin")));
    }

    [Fact]
    public async Task Lista_de_concursos_filtra_por_modalidade_situacao_e_ano()
    {
        using var cliente = NovoCliente();

        var todos = Texto(await cliente.GetStringAsync("/Concursos"));
        Assert.Contains("2 concurso(s)", todos);
        Assert.Contains("<option value=\"Quina\">Quina</option>", todos);

        var quina = Texto(await cliente.GetStringAsync("/Concursos?loteria=Quina"));
        Assert.Contains("1 de 2 concurso(s)", quina);
        Assert.Contains("<option value=\"Quina\" selected=\"selected\">Quina</option>", quina);
        Assert.Contains("Quina de Natal</strong>", quina);
        Assert.DoesNotContain("Mega da Virada</strong>", quina);

        var aberto = Texto(await cliente.GetStringAsync("/Concursos?situacao=Arrecadando&ano=2026"));
        Assert.Contains("Mega da Virada</strong>", aberto);
        Assert.DoesNotContain("Quina de Natal</strong>", aberto);

        var nenhum = Texto(await cliente.GetStringAsync("/Concursos?loteria=Quina&situacao=Arrecadando"));
        Assert.Contains("Nenhum concurso com esses filtros", nenhum);
        Assert.Contains("href=\"/Concursos\">Limpar</a>", nenhum);
    }

    [Fact]
    public async Task Planilha_sem_numero_abre_o_ultimo_concurso_em_aberto()
    {
        // Um encerrado com sorteio depois da Mega da Virada (em aberto) não toma o lugar dela.
        Concursos(r => r.Salvar(new Concurso
        {
            Id = "quina-de-janeiro",
            Titulo = "Quina de Janeiro",
            Loteria = TipoConcurso.Quina,
            DataSorteio = new DateOnly(2027, 1, 5),
            Situacao = SituacaoConcurso.Encerrado,
            ValorPorJogo = 3m
        }));
        using var cliente = NovoCliente();

        var planilha = await cliente.GetStringAsync("/planilha");

        Assert.Contains("Mega da Virada", planilha);
        Assert.DoesNotContain("Quina de Janeiro", planilha);
    }

    [Fact]
    public async Task Planilha_conta_os_jogos_pagos_no_total_aplicado()
    {
        // Apostas efetivadas não digitadas: valem as 2 apostas do comprovante da Mega (R$ 6 cada).
        var concurso = Concursos(r => r.Obter(Aberto));
        concurso.ApostasEfetivadas = 0;
        Concursos(r => r.Salvar(concurso));
        using var cliente = NovoCliente();

        foreach (var endereco in new[] { $"/planilha/{Aberto}", $"/Concursos/Planilha/{Aberto}" })
        {
            var texto = Texto(await cliente.GetStringAsync(endereco));
            Assert.Contains("<th scope=\"row\">R$ Total aplicado em jogos</th><td>R$ 12,00</td>", texto);
            Assert.Contains("<th scope=\"row\">Apostas efetivadas</th><td>2</td>", texto);
            Assert.Contains("<th scope=\"row\">R$ À realizar</th><td>R$ 20,00</td>", texto);
        }
    }

    [Fact]
    public async Task Planilha_no_celular_mostra_aposta_e_premio_estimado_antes_da_planilha_completa()
    {
        using var cliente = NovoCliente();

        foreach (var endereco in new[] { $"/planilha/{Aberto}", $"/Concursos/Planilha/{Aberto}" })
        {
            var texto = Texto(await cliente.GetStringAsync(endereco));
            var inicio = texto.IndexOf("bb-planilha-celular d-md-none", StringComparison.Ordinal);
            var fim = texto.IndexOf("Planilha completa", StringComparison.Ordinal);
            Assert.True(inicio > 0 && fim > inicio, $"{endereco}: a versão do celular não veio antes da planilha completa.");

            // Só participante, aposta e prêmio estimado: Ana tem R$ 14 de R$ 32, 14 × 85 ÷ 32 = 37,1875% dos R$ 600 milhões.
            var celular = texto[inicio..fim];
            Assert.Contains("<th scope=\"col\">Participante</th> <th scope=\"col\" class=\"text-end\">Valor apostado</th> " +
                "<th scope=\"col\" class=\"text-end\">Prêmio estimado</th>", celular);
            Assert.Contains("<th scope=\"row\">Ana Exemplo</th> <td class=\"text-end\">R$ 14,00</td> " +
                "<td class=\"text-end bb-planilha-celular__premio\">R$ 223.125.000,00</td>", celular);
            Assert.Contains("<th scope=\"row\">Total (4)</th> <td class=\"text-end\">R$ 32,00</td>", celular);
            Assert.DoesNotContain("%", celular);

            // A planilha completa continua inteira depois, com um só valor por participante.
            Assert.Contains("<th scope=\"row\">R$ Total arrecadado</th><td>R$ 32,00</td>", texto[fim..]);
            Assert.DoesNotContain("Saldo em conta", texto);
        }
    }

    [Fact]
    public async Task Extrato_em_ofx_vai_para_a_revisao_dos_pix_e_arquivo_estranho_e_recusado()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);

        const string ofx = "OFXHEADER:100\nDATA:OFXSGML\n\n<OFX><BANKTRANLIST>\n<STMTTRN>\n<TRNTYPE>CREDIT\n" +
            "<DTPOSTED>20261210\n<TRNAMT>18.00\n<FITID>F1\n<CHECKNUM>101010\n" +
            "<MEMO>CRED PIX CHAVE Gustavo Exemplo de Oliveira Neto\n</BANKTRANLIST></OFX>\n";

        async Task<HttpResponseMessage> EnviarArquivo(string nome, byte[] conteudo)
        {
            var token = TokenAntiforgery.Match(await cliente.GetStringAsync("/Carteiras"));
            Assert.True(token.Success, "A tela das carteiras não trouxe o token antiforgery.");

            using var formulario = new MultipartFormDataContent
            {
                { new StringContent(WebUtility.HtmlDecode(token.Groups[1].Value)), "__RequestVerificationToken" },
                { new ByteArrayContent(conteudo), "arquivo", nome }
            };

            return await cliente.PostAsync("/Carteiras/LerExtrato", formulario);
        }

        using (var resposta = await EnviarArquivo("extrato.ofx", Encoding.Latin1.GetBytes(ofx)))
        {
            var html = await resposta.Content.ReadAsStringAsync();
            Assert.True(resposta.StatusCode == HttpStatusCode.OK, $"{(int)resposta.StatusCode} {string.Join(" | ", _site.TirarErros())}");
            Assert.Contains("Gustavo Exemplo de Oliveira Neto", html);   // o nome inteiro, sem o corte do PDF
            Assert.Contains("101010", html);
            Assert.Contains("action=\"/Carteiras/ImportarPix\"", html);
        }

        using (var resposta = await EnviarArquivo("foto.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 }))
        {
            Assert.Equal(HttpStatusCode.Redirect, resposta.StatusCode);
            Assert.Equal("/Carteiras", resposta.Headers.Location?.OriginalString);
            Assert.Contains("não é um extrato em PDF, OFX ou CSV", Texto(await cliente.GetStringAsync("/Carteiras")));
        }
    }

    [Fact]
    public async Task Importar_pix_pela_carteira_cria_o_participante_e_credita_o_valor()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);

        // Um PIX marcado sem valor: nada é importado e a revisão volta.
        using (var problema = await EnviarRevisaoPix(cliente, ("Helena Nova", "15,00"), ("Fulano Sem Valor", "0,00")))
        {
            Assert.True(problema.StatusCode == HttpStatusCode.OK, $"{(int)problema.StatusCode} {string.Join(" | ", _site.TirarErros())}");
            Assert.Contains("1 PIX marcado(s) com problema. Nada foi importado", await problema.Content.ReadAsStringAsync());
        }

        Assert.DoesNotContain(Participantes(r => r.Listar()), p => p.Nome == "Helena Nova");

        using (var importar = await EnviarRevisaoPix(cliente, ("Helena Nova", "15,00"), ("Ana Exemplo", "4,50")))
        {
            Assert.Equal(HttpStatusCode.Redirect, importar.StatusCode);
            Assert.Equal("/Carteiras", importar.Headers.Location?.OriginalString);
        }

        Assert.Contains("2 PIX importado(s), total de R$ 19,50", Texto(await cliente.GetStringAsync("/Carteiras")));
        var helena = Participantes(r => r.Listar()).Single(p => p.Nome == "Helena Nova").Id;
        Assert.Equal(15m, Carteiras(r => r.ObterSaldo(helena)));
        Assert.Equal(5.05m, Carteiras(r => r.ObterSaldo(_ana)));
        Assert.Contains("2 PIX na carteira: Ana Exemplo", Texto(await cliente.GetStringAsync("/Alteracoes")));

        // O PIX ainda não usado pode ser excluído pelo extrato da carteira.
        var extrato = await cliente.GetStringAsync($"/Carteiras/Participante/{helena}");
        var excluir = Regex.Match(extrato, "action=\"(/Carteiras/ExcluirPix/[^\"]+)\"");
        Assert.True(excluir.Success, "O extrato não trouxe o botão de excluir o PIX.");

        using (var excluido = await Enviar(cliente, WebUtility.HtmlDecode(excluir.Groups[1].Value), new List<KeyValuePair<string, string>>()))
        {
            Assert.Equal($"/Carteiras/Participante/{helena}", excluido.Headers.Location?.OriginalString);
        }

        Assert.Equal(0m, Carteiras(r => r.ObterSaldo(helena)));
    }

    [Fact]
    public async Task Vincular_participantes_debita_a_carteira_e_recusa_a_tela_desatualizada()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);
        var bruno = Participantes(r => r.Listar()).Single(p => p.Nome == "Bruno Teste").Id;

        // Só quem tem saldo, por nome, com o saldo já preenchido: Ana (R$ 0,55) e Bruno (R$ 1,27).
        var tela = Texto(await cliente.GetStringAsync($"/Admin/VincularParticipantes/{Aberto}"));
        Assert.True(tela.IndexOf("Ana Exemplo", StringComparison.Ordinal) < tela.IndexOf("Bruno Teste", StringComparison.Ordinal));
        Assert.DoesNotContain("Carla Modelo", tela);
        Assert.Contains("name=\"linhas[1].Valor\" value=\"1,27\"", tela);

        // Valor inválido: nada é vinculado e a tela volta com o problema e o texto digitado.
        using (var invalido = await EnviarVinculacao(cliente, Aberto, (_ana, "abc", "14,00"), (bruno, "1,27", "0,00")))
        {
            Assert.True(invalido.StatusCode == HttpStatusCode.OK, $"{(int)invalido.StatusCode} {string.Join(" | ", _site.TirarErros())}");
            var html = Texto(await invalido.Content.ReadAsStringAsync());
            Assert.Contains("1 valor com problema. Nada foi vinculado", html);
            Assert.Contains("value=\"abc\"", html);
        }

        Assert.Equal(1.27m, Carteiras(r => r.ObterSaldo(bruno)));

        // Ana com R$ 3,00 (passa do saldo de R$ 0,55) e Bruno com o saldo todo.
        using (var vincular = await EnviarVinculacao(cliente, Aberto, (_ana, "3,00", "14,00"), (bruno, "1,27", "0,00")))
        {
            Assert.Equal(HttpStatusCode.Redirect, vincular.StatusCode);
            Assert.Equal($"/Admin/Editar/{Aberto}#participantes", vincular.Headers.Location?.OriginalString);
        }

        var editar = Texto(await cliente.GetStringAsync($"/Admin/Editar/{Aberto}"));
        Assert.Contains("2 participantes vinculados a Mega da Virada, total de R$ 4,27.", editar);
        Assert.Contains("Atenção: a carteira ficou negativa para Ana Exemplo", editar);

        var concurso = Concursos(r => r.Obter(Aberto));
        Assert.Equal(17m, concurso.Participantes.Single(p => p.Nome == "Ana Exemplo").ValorApostado);
        Assert.Equal(1.27m, concurso.Participantes.Single(p => p.Nome == "Bruno Teste").ValorApostado);
        Assert.Equal(-2.45m, Carteiras(r => r.ObterSaldo(_ana)));
        Assert.Equal(0m, Carteiras(r => r.ObterSaldo(bruno)));

        // A mesma tela enviada de novo (duplo clique, outra aba): recusada, sem debitar em dobro.
        using (var repetida = await EnviarVinculacao(cliente, Aberto, (bruno, "1,27", "0,00")))
        {
            Assert.Equal(HttpStatusCode.Redirect, repetida.StatusCode);
            Assert.Equal($"/Admin/VincularParticipantes/{Aberto}", repetida.Headers.Location?.OriginalString);
        }

        Assert.Contains("Nada foi vinculado: abra a tela de novo e confira.", Texto(await cliente.GetStringAsync($"/Admin/VincularParticipantes/{Aberto}")));
        Assert.Equal(0m, Carteiras(r => r.ObterSaldo(bruno)));

        // Na lista do concurso: alterar o valor e remover acertam a carteira.
        Assert.Contains($"action=\"/Admin/AlterarValorParticipante/{Aberto}\"", editar);

        using (await Enviar(cliente, $"/Admin/AlterarValorParticipante/{Aberto}", new List<KeyValuePair<string, string>>
        {
            new("nome", "Ana Exemplo"),
            new("valor", "14,55")
        }))
        {
        }

        Assert.Equal(14.55m, Concursos(r => r.Obter(Aberto)).Participantes.Single(p => p.Nome == "Ana Exemplo").ValorApostado);
        Assert.Equal(0m, Carteiras(r => r.ObterSaldo(_ana)));

        using (await Enviar(cliente, $"/Admin/RemoverParticipante/{Aberto}", new List<KeyValuePair<string, string>> { new("nome", "Bruno Teste") }))
        {
        }

        Assert.DoesNotContain(Concursos(r => r.Obter(Aberto)).Participantes, p => p.Nome == "Bruno Teste");
        Assert.Equal(1.27m, Carteiras(r => r.ObterSaldo(bruno)));

        // No concurso encerrado e com o prêmio pago, a tela avisa e não deixa vincular.
        var encerrado = Texto(await cliente.GetStringAsync($"/Admin/VincularParticipantes/{Encerrado}"));
        Assert.Contains("já foi lançado nas carteiras", encerrado);
        Assert.DoesNotContain("Vincular ao concurso", encerrado);
    }

    [Fact]
    public async Task Pagina_do_participante_aceita_nome_com_barra()
    {
        // Casais e grupos aparecem com barra no nome.
        _banco.Entrar(Aberto, "Gil/Lia Casal", 6m);
        using var cliente = NovoCliente();

        Assert.Contains("href=\"/participante/Gil/Lia%20Casal\"", await cliente.GetStringAsync($"/Concursos/Detalhe/{Aberto}"));

        foreach (var endereco in new[] { "/participante/Gil/Lia%20Casal", "/participante/Gil%2FLia%20Casal" })
        {
            using var resposta = await cliente.GetAsync(endereco);
            Assert.True(resposta.StatusCode == HttpStatusCode.OK, $"{endereco}: {(int)resposta.StatusCode}");
            Assert.Contains("<span>Gil/Lia Casal</span>", await resposta.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Aceite_das_regras_fica_registrado_com_nome_versao_e_data()
    {
        using var cliente = NovoCliente();

        // Sem declarar a maioridade, nada é gravado.
        using var semMaioridade = await AceitarRegras(cliente, "Ana Exemplo", maiorDeIdade: false);
        Assert.Equal(HttpStatusCode.OK, semMaioridade.StatusCode);
        Assert.Contains("Só pessoas com 18 anos ou mais podem participar.", await semMaioridade.Content.ReadAsStringAsync());

        // Nome que só fica curto depois de tirar os espaços: erro no campo, não erro 500.
        using var curto = await AceitarRegras(cliente, " a    b ", maiorDeIdade: true);
        Assert.Equal(HttpStatusCode.OK, curto.StatusCode);
        Assert.Contains("Informe o nome completo", await curto.Content.ReadAsStringAsync());

        using var aceito = await AceitarRegras(cliente, "  Ana   Exemplo ", maiorDeIdade: true);
        Assert.Equal(HttpStatusCode.Redirect, aceito.StatusCode);
        Assert.Equal("/Home/Regras#aceite", aceito.Headers.Location?.OriginalString);

        var confirmacao = Texto(await cliente.GetStringAsync("/Home/Regras"));
        Assert.Contains("Aceite registrado.", confirmacao);
        Assert.Contains($"Ana Exemplo aceitou as regras da versão {VersaoRegras.Atual}", confirmacao);
        Assert.Contains("Pedir a chave PIX no WhatsApp", confirmacao);

        await Entrar(cliente);
        var aceites = Texto(await cliente.GetStringAsync("/Participantes/Aceites"));
        Assert.Contains("1 aceite", aceites);
        Assert.Contains("Ana Exemplo", aceites);
        Assert.Contains("Versão atual", Texto(await cliente.GetStringAsync("/Participantes")));
    }

    [Fact]
    public async Task Favoritos_sao_cadastrados_enviados_com_os_gerados_e_excluidos()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);
        Assert.Contains("Nenhum favorito da Mega-Sena ainda", await cliente.GetStringAsync("/Jogos/Gerar?TipoConcurso=0"));

        using (await Enviar(cliente, "/Favoritos/Adicionar", new() { new("loteria", "MegaSena"), new("jogos", "01 04 22 34 47 51\n03 05 12 18 25 38\n51 47 34 22 04 01") }))
        {
        }

        var lista = Texto(await cliente.GetStringAsync("/Favoritos"));
        Assert.Contains("2 jogos cadastrados nos favoritos da Mega-Sena. 1 jogo repetido foi ignorado.", lista);
        Assert.Contains("Mega-Sena (2)", lista);

        // A opção é de quem gera: sem marcar, os favoritos não vão; marcada, contam no total.
        Assert.DoesNotContain("bb-selo--favorito", await cliente.GetStringAsync("/Jogos/Gerar?TipoConcurso=0&TotalJogosEnviar=5&Processar=true"));
        var gerados = Texto(await cliente.GetStringAsync("/Jogos/Gerar?TipoConcurso=0&TotalJogosEnviar=5&Processar=true&IncluirFavoritos=true"));
        Assert.Contains("<strong>5</strong> jogo(s): 2 favoritos e 3 gerados", gerados);
        Assert.Contains("let arrayNumeros = &quot;1,4,22,34,47,51|3,5,12,18,25,38|", gerados);

        // Só os favoritos, enviados à fila do concurso.
        var pagina = await cliente.GetStringAsync("/Jogos/Gerar?TipoConcurso=0&TotalJogosEnviar=0&Processar=true&IncluirFavoritos=true");
        var jogos = Regex.Match(pagina, "<textarea name=\"jogos\"[^>]*>([^<]*)</textarea>");
        Assert.True(jogos.Success);
        using (await Enviar(cliente, "/Jogos/EnviarAoConcurso", new() { new("concursoId", Aberto), new("tipoConcurso", "MegaSena"), new("jogos", WebUtility.HtmlDecode(jogos.Groups[1].Value)) }))
        {
        }

        Assert.Equal(new[] { "1,4,22,34,47,51", "3,5,12,18,25,38" }, Concursos(r => r.Obter(Aberto)).Fila.Skip(2).Select(f => f.Dezenas));

        using (var db = _banco.CriarContexto())
        {
            var id = db.JogosFavoritos.OrderBy(f => f.Id).First().Id;
            using var excluir = await Enviar(cliente, "/Favoritos/Excluir", new() { new("loteria", "MegaSena"), new("id", $"{id}") });
        }

        Assert.Contains("Jogo 01 04 22 34 47 51 excluído dos favoritos.", await cliente.GetStringAsync("/Favoritos"));
        using (await Enviar(cliente, "/Favoritos/ExcluirTodos", new() { new("loteria", "MegaSena") }))
        {
        }

        Assert.Contains("Nenhum favorito ainda", await cliente.GetStringAsync("/Favoritos"));
    }

    [Fact]
    public async Task Favorito_invalido_volta_ao_campo_com_o_que_foi_digitado()
    {
        using var cliente = NovoCliente();
        await Entrar(cliente);
        var token = TokenAntiforgery.Match(await cliente.GetStringAsync("/Favoritos?loteria=Quina"));

        using var resposta = await cliente.PostAsync("/Favoritos/Adicionar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["loteria"] = "Quina",
            ["jogos"] = "1 2 3 4 5\n7 8 99 10 11",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
        }));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var html = await resposta.Content.ReadAsStringAsync();
        Assert.Contains("O jogo 2 tem dezenas fora do intervalo da Quina", html);
        Assert.Contains("7 8 99 10 11</textarea>", html);
        Assert.Contains("Nenhum favorito ainda", html);

        using var invalida = await cliente.GetAsync("/Favoritos?loteria=NaoExiste");
        Assert.Equal(HttpStatusCode.NotFound, invalida.StatusCode);
    }

    private static async Task<HttpResponseMessage> AceitarRegras(HttpClient cliente, string nome, bool maiorDeIdade)
    {
        var token = TokenAntiforgery.Match(await cliente.GetStringAsync("/Home/Regras"));
        Assert.True(token.Success, "A página de regras não trouxe o token antiforgery.");

        return await cliente.PostAsync("/Home/Regras", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Aceite.Nome"] = nome,
            ["Aceite.MaiorDeIdade"] = maiorDeIdade ? "true" : "false",
            ["Aceite.LiEAceito"] = "true",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
        }));
    }

    // Site ------------------------------------------------------------------

    /// <summary>Sem seguir redirecionamentos: um 302 para o login não passa por página aberta.</summary>
    private HttpClient NovoCliente() =>
        _site.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task Entrar(HttpClient cliente)
    {
        var formulario = await cliente.GetStringAsync("/Admin/Entrar");
        var token = TokenAntiforgery.Match(formulario);
        Assert.True(token.Success, "A tela de login não trouxe o token antiforgery.");

        using var resposta = await cliente.PostAsync("/Admin/Entrar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Senha"] = SenhaAdmin,
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
        }));

        Assert.Equal(HttpStatusCode.Redirect, resposta.StatusCode);
        Assert.Equal("/Admin", resposta.Headers.Location?.OriginalString);
    }

    /// <summary>Envia um formulário da administração com o token antiforgery de uma tela de participante.</summary>
    private async Task<HttpResponseMessage> Enviar(HttpClient cliente, string endereco, List<KeyValuePair<string, string>> campos)
    {
        var token = TokenAntiforgery.Match(await cliente.GetStringAsync($"/Participantes/Editar/{_ana}"));
        Assert.True(token.Success, "A tela do participante não trouxe o token antiforgery.");
        campos.Add(new("__RequestVerificationToken", WebUtility.HtmlDecode(token.Groups[1].Value)));

        var resposta = await cliente.PostAsync(endereco, new FormUrlEncodedContent(campos));
        Assert.Equal(HttpStatusCode.Redirect, resposta.StatusCode);
        return resposta;
    }

    /// <summary>
    /// Volta à revisão dos PIX do extrato com um PIX válido de <paramref name="nome"/>
    /// e outro sem valor: nada é importado e a revisão aparece de novo (200).
    /// </summary>
    private Task<HttpResponseMessage> EnviarRevisaoPix(HttpClient cliente, params (string Participante, string Valor)[] linhas) =>
        EnviarRevisaoPix(cliente, linhas.Select((l, i) => (i, l.Participante, l.Valor)).ToArray());

    /// <summary>Envia a revisão dos PIX do extrato, como a tela de revisão faz, com todos os PIX marcados.</summary>
    private async Task<HttpResponseMessage> EnviarRevisaoPix(HttpClient cliente, (int Indice, string Participante, string Valor)[] linhas)
    {
        var token = TokenAntiforgery.Match(await cliente.GetStringAsync("/Carteiras"));
        Assert.True(token.Success, "A tela das carteiras não trouxe o token antiforgery.");

        var campos = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", WebUtility.HtmlDecode(token.Groups[1].Value))
        };

        foreach (var (i, participante, valorLinha) in linhas)
        {
            campos.Add(new($"Linhas[{i}].Selecionado", "true"));
            campos.Add(new($"Linhas[{i}].DataHora", $"2026-12-10T09:0{i}:00"));
            campos.Add(new($"Linhas[{i}].Documento", $"99{i}"));
            campos.Add(new($"Linhas[{i}].Historico", "CRED PIX CHAVE"));
            campos.Add(new($"Linhas[{i}].NomeExtrato", participante));
            campos.Add(new($"Linhas[{i}].Participante", participante));
            campos.Add(new($"Linhas[{i}].Valor", valorLinha));
        }

        return await cliente.PostAsync("/Carteiras/ImportarPix", new FormUrlEncodedContent(campos));
    }

    /// <summary>Envia o formulário "Vincular participantes" do concurso: participante, valor digitado e o que ele tinha no concurso.</summary>
    private async Task<HttpResponseMessage> EnviarVinculacao(HttpClient cliente, string concurso, params (int ParticipanteId, string Valor, string NoConcursoAntes)[] linhas)
    {
        var token = TokenAntiforgery.Match(await cliente.GetStringAsync($"/Admin/VincularParticipantes/{concurso}"));
        Assert.True(token.Success, "A tela de vincular participantes não trouxe o token antiforgery.");

        var campos = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", WebUtility.HtmlDecode(token.Groups[1].Value))
        };

        for (var i = 0; i < linhas.Length; i++)
        {
            campos.Add(new($"linhas[{i}].ParticipanteId", $"{linhas[i].ParticipanteId}"));
            campos.Add(new($"linhas[{i}].Valor", linhas[i].Valor));
            campos.Add(new($"linhas[{i}].NoConcursoAntes", linhas[i].NoConcursoAntes));
        }

        return await cliente.PostAsync($"/Admin/VincularParticipantes/{concurso}", new FormUrlEncodedContent(campos));
    }

    /// <summary>
    /// O HTML com cada sequência de espaços (quebras de linha da view e o espaço
    /// não separável dos valores em reais) trocada por um espaço comum.
    /// </summary>
    private static string Texto(string html) =>
        Regex.Replace(html.Replace("&#xA0;", " ").Replace("&nbsp;", " "), @"\s+", " ");

    /// <summary>Abre a página; anota em <paramref name="falhas"/> o que não veio certo, com o erro registrado pelo site.</summary>
    private async Task<string?> Abrir(HttpClient cliente, Pagina pagina, List<string> falhas)
    {
        using var resposta = await cliente.GetAsync(pagina.Endereco);
        var html = await resposta.Content.ReadAsStringAsync();
        var erros = _site.TirarErros();

        if (resposta.StatusCode != HttpStatusCode.OK)
        {
            var destino = resposta.Headers.Location is { } local ? $" → {local}" : string.Empty;
            falhas.Add($"{pagina.Endereco}: {(int)resposta.StatusCode} {resposta.StatusCode}{destino}"
                + string.Concat(erros.Select(e => Environment.NewLine + e)));
            return null;
        }

        if (pagina.DeveMostrar != null && !html.Contains(pagina.DeveMostrar))
        {
            falhas.Add($"{pagina.Endereco}: não mostra \"{pagina.DeveMostrar}\"");
        }

        return html;
    }

    private static string Relatorio(List<string> falhas) =>
        $"{falhas.Count} página(s) com problema:{Environment.NewLine}{string.Join(Environment.NewLine, falhas)}";

    // Dados de exemplo --------------------------------------------------------

    /// <summary>
    /// Um concurso encerrado, com o prêmio pago nas carteiras, e o concurso em
    /// aberto da página inicial, com os participantes vinculados com o saldo da
    /// carteira (PIX e parte do prêmio), comprovante e jogos na fila.
    /// </summary>
    private (string Comprovante, int Ana) Semear()
    {
        Concursos(r => r.Salvar(new Concurso
        {
            Id = Encerrado,
            Titulo = "Quina de Natal",
            Loteria = TipoConcurso.Quina,
            NumeroConcurso = 6900,
            DataSorteio = new DateOnly(2026, 12, 1),
            Situacao = SituacaoConcurso.Arrecadando,
            Premio = 1_000_000m,
            ValorPorJogo = 3m,
            ApostasEfetivadas = 10,
            Resultado = "5,12,23,44,61"
        }));
        _banco.Entrar(Encerrado, Pix("Ana Exemplo", 20m, 1), Pix("Bruno Teste", 10m, 2), Pix(EvaCortada, 5m, 5));
        Concursos(r =>
        {
            var quina = r.Obter(Encerrado);
            quina.Situacao = SituacaoConcurso.Encerrado;
            r.Salvar(quina);
        });
        var comprovante = Concursos(r => r.AdicionarComprovante(Encerrado, "recibo-quina.pdf", Pdf("quina"), "1001",
            new[] { "5,12,30,40,50", "1,2,3,4,6" })).Arquivo;
        Concursos(r => r.DefinirPremiosFaixa(Encerrado, new Dictionary<int, decimal> { [2] = 4.5m }));
        Carteiras(r => r.LancarPremios(Encerrado,
            new Dictionary<string, decimal> { ["Ana Exemplo"] = 2.55m, ["Bruno Teste"] = 1.27m }, null));

        Concursos(r => r.Salvar(new Concurso
        {
            Id = Aberto,
            Titulo = "Mega da Virada",
            Loteria = TipoConcurso.MegaSena,
            NumeroConcurso = 2955,
            DataSorteio = new DateOnly(2026, 12, 31),
            Situacao = SituacaoConcurso.Arrecadando,
            Premio = 600_000_000m,
            ValorPorJogo = 6m,
            ApostasEfetivadas = 5
        }));
        _banco.Entrar(Aberto, Pix("Ana Exemplo", 12m, 3), Pix("Carla Modelo", 6m, 4));
        _banco.Entrar(Aberto, "Davi Avulso", 6m);
        _banco.Entrar(Aberto, EvaCompleta, 6m);
        var ana = Carteiras(r => r.ListarSaldos()).Single(s => s.Nome == "Ana Exemplo").ParticipanteId;
        _banco.Vincular(Aberto, ("Ana Exemplo", 2m));   // parte do prêmio da Quina
        Concursos(r => r.AdicionarComprovante(Aberto, "recibo-mega.pdf", Pdf("mega"), "2001",
            new[] { "1,2,3,4,5,6", "7,8,9,10,11,12" }));
        Concursos(r => r.AdicionarNaFila(Aberto, new[] { "1,2,3,4,5,6", "13,14,15,16,17,18" }));

        Historico(r => r.Adicionar(TipoConcurso.Quina, new[] { new[] { 5, 12, 23, 44, 61 } }, 6900, new DateOnly(2026, 12, 1)));
        Historico(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 4, 10, 28, 34, 49, 59 } }, 2954, new DateOnly(2026, 12, 13)));

        return (comprovante, ana);
    }

    private static PixParaImportar Pix(string nome, decimal valor, int minuto) =>
        new(new DateTime(2026, 11, 27, 13, minuto, 0), $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    private static MemoryStream Pdf(string texto) => new(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 " + texto));

    private T Concursos<T>(Func<ConcursoRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ConcursoRepository(db));
    }

    private void Concursos(Action<ConcursoRepository> acao) => Concursos(r => { acao(r); return 0; });

    private T Carteiras<T>(Func<CarteiraRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new CarteiraRepository(db));
    }

    private void Carteiras(Action<CarteiraRepository> acao) => Carteiras(r => { acao(r); return 0; });

    private T Participantes<T>(Func<ParticipanteRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ParticipanteRepository(db));
    }

    private void Historico(Action<HistoricoSorteiosRepository> acao)
    {
        using var db = _banco.CriarContexto();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        acao(new HistoricoSorteiosRepository(db, cache));
    }

    /// <summary>
    /// O site com o banco temporário dos testes. Ambiente "Testes": não lê o
    /// appsettings.Development.json (banco de desenvolvimento) nem os
    /// user-secrets; sem a conexão daqui, o site nem sobe.
    /// </summary>
    private sealed class SiteDeTeste(string conexao, string senhaAdmin) : WebApplicationFactory<Program>
    {
        private readonly ConcurrentQueue<string> _erros = new();

        /// <summary>Erros registrados pelo site desde a última chamada (exceções resumidas).</summary>
        public IReadOnlyList<string> TirarErros()
        {
            var erros = new List<string>();

            while (_erros.TryDequeue(out var erro))
            {
                erros.Add(erro);
            }

            return erros;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Lidas pelo Program.cs antes do Build: UseSetting chega como argumento de linha de comando.
            builder.UseEnvironment("Testes");
            builder.UseSetting("ConnectionStrings:Bolao", conexao);
            builder.UseSetting("Admin:Senha", senhaAdmin);
            builder.UseSetting("ResultadosApi:Habilitada", "false");
            builder.ConfigureLogging(log => log.AddProvider(new ColetorDeErros(_erros)));
        }
    }

    /// <summary>Guarda as mensagens de erro do site (com as primeiras linhas da exceção) para o relatório do teste.</summary>
    private sealed class ColetorDeErros(ConcurrentQueue<string> erros) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoria) => this;

        public void Dispose()
        {
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel nivel) => nivel >= LogLevel.Error;

        public void Log<TState>(LogLevel nivel, EventId evento, TState estado, Exception? excecao, Func<TState, Exception?, string> formatar)
        {
            if (!IsEnabled(nivel))
            {
                return;
            }

            var texto = excecao?.ToString() ?? formatar(estado, excecao);
            erros.Enqueue("    " + string.Join(Environment.NewLine + "    ", texto.Split('\n').Take(12).Select(l => l.TrimEnd())));
        }
    }
}
