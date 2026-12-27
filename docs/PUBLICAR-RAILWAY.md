# Publicar o BolãoVille no Railway

O repositório já está pronto para o Railway: o `Dockerfile` da raiz (com o
Tesseract para ler os extratos no Linux) é encontrado e usado sozinho no
build. A cada push no `master`, o Railway publica a nova versão.

Hoje o site está em <https://bolaobigode-production.up.railway.app>
(projeto `sincere-ambition`, serviços `BolaoBigode` e `Postgres`). Os passos
abaixo servem para refazer a publicação do zero.

Siga a ordem: o banco é criado e recebe os seus dados **antes** do site subir
pela primeira vez.

## 1. Criar o projeto e o banco

1. Entre em <https://railway.com> com a sua conta do GitHub.
2. **New Project** → **Deploy PostgreSQL**. Isso cria um projeto só com o banco.
3. O banco nasce privado: só os serviços do projeto o acessam. Para copiar os
   dados no passo 2, libere um acesso temporário: serviço **Postgres** →
   **Settings** → **Networking** → **Public Access** (porta **5432**). Isso
   cria um *TCP Proxy*.
4. Aba **Variables**: copie o valor de `DATABASE_PUBLIC_URL`, que aparece
   depois do item anterior.

> Começar sem dados? Pule os itens 3 e 4 e o passo 2: na primeira execução
> o site cria as tabelas e busca nas APIs o histórico de sorteios (leva cerca
> de um minuto depois que o site sobe).

## 2. Levar os dados atuais para o Railway

No PowerShell, na pasta do repositório, com o banco local rodando
(`docker compose up -d`):

```powershell
# Cópia do banco local (sem as chaves de login de desenvolvimento)
docker exec bolaoville-postgres pg_dump -U bolao -d bolao -Fc --exclude-table-data=data_protection_keys -f /tmp/bolao.dump
docker cp bolaoville-postgres:/tmp/bolao.dump .\bolao.dump

# Restaura no Railway numa única transação: entra tudo ou nada
# (cole a DATABASE_PUBLIC_URL entre as aspas)
docker run --rm -v "${PWD}:/dados" postgres:17-alpine pg_restore --clean --if-exists --no-owner --no-acl --single-transaction -d "COLE_AQUI_A_DATABASE_PUBLIC_URL" /dados/bolao.dump

# Apague a cópia local depois: ela tem os dados dos participantes
Remove-Item .\bolao.dump
```

Se o banco local estiver sem alguma migração recente, tudo bem: o site
aplica as que faltarem ao iniciar.

Terminada a cópia, **remova o acesso público** do banco, na mesma tela
(**Settings** → **Networking** do Postgres) ou pela CLI do Railway:

```powershell
railway tcp-proxy list --service Postgres
railway tcp-proxy delete ID_DO_PROXY --service Postgres --yes
```

## 3. Publicar o site

1. No projeto, **+ Create** (ou **+ New**) → **GitHub Repo** →
   `Rafaelsads/BolaoBigode`. O Railway encontra o `Dockerfile` na raiz e o
   usa no build.
2. No novo serviço → aba **Variables**, adicione:

   | Variável       | Valor                                             |
   |----------------|---------------------------------------------------|
   | `DATABASE_URL` | `${{Postgres.DATABASE_URL}}` (referência ao banco, pela rede interna) |
   | `Admin__Senha` | uma senha forte e nova para a área do administrador |

3. Aba **Settings** → **Deploy** → **Healthcheck Path**: `/saude`. Com isso,
   a cada push o Railway só passa os visitantes para a nova versão depois que
   ela responde; até lá, a anterior continua no ar. O tempo de espera padrão
   (300 segundos) e o reinício automático em caso de falha já servem.
4. Aba **Settings** → **Networking** → **Generate Domain**. Se pedir a porta,
   informe **8080**. O endereço fica parecido com
   `bolaobigode-production.up.railway.app`.
5. Aguarde o deploy ficar verde (aba **Deployments**) e abra o endereço.

## 4. Conferir

- A página inicial mostra o concurso atual e os últimos resultados, cada um
  com o próximo concurso e o prêmio estimado.
- **Admin** → **Histórico de sorteios**: o quadro "Atualização automática"
  mostra o histórico oficial, o próximo concurso e a última atualização.
- **Admin** → entre com a senha do passo 3 e envie um extrato: os PIX devem
  aparecer para revisão.
- Depois de cada push no `master`, o login do administrador continua valendo
  (as chaves ficam no banco).

## Problemas comuns

| Sintoma | Causa provável |
|---|---|
| Deploy falha na verificação de saúde | Veja **Deployments → View logs**. "Connection string não configurada": falta `DATABASE_URL`. |
| `could not translate host name "....proxy.rlwy.net"` no passo 2 | O acesso público acabou de ser criado e o endereço ainda não propagou. Espere um ou dois minutos e repita. |
| Tela do admin diz "A senha de administrador não está configurada" | Falta `Admin__Senha`. |
| Site abre sem dados | O passo 2 não foi feito ou foi feito em outro banco. |
| Resultados não atualizam | **Admin → Histórico de sorteios** mostra o erro da última atualização; os detalhes ficam em **Deployments → View logs**. Se as duas APIs estiverem fora do ar, use o "Lançamento manual" da mesma tela. |

## Bom saber

- **Custos**: o Railway cobra pelo uso (CPU, memória e banco). Confira o plano
  e os limites atuais em <https://railway.com/pricing> e defina um limite de
  gasto em **Settings → Usage** do workspace.
- **O que fica público**: tudo o que a parte pública já mostra (participantes,
  valores, jogos, comprovantes, chave PIX e WhatsApp do `appsettings.json`).
  A administração exige a senha, e o login tem limite de 5 tentativas por minuto.
- **Resultados das loterias**: vêm sozinhos da API do Portal de Loterias da
  Caixa (`servicebus2.caixa.gov.br`), ao iniciar e a cada 30 minutos, com o
  rateio dos prêmios e o próximo concurso. A reserva é a
  [loterias-api](https://github.com/guto-alves/loterias-api), que também
  entrega todos os concursos de uma vez na primeira carga. Para mudar o
  intervalo, crie a variável `ResultadosApi__IntervaloMinutos` (mínimo 5);
  `ResultadosApi__Habilitada=false` desliga a atualização.
- **Trocar a senha do administrador**: altere `Admin__Senha` na aba
  **Variables** do serviço `BolaoBigode`; o site é publicado de novo sozinho.
- **Backup**: o Railway faz backups do volume do banco conforme o plano. Para
  ter uma cópia sua, ligue o acesso público (passo 1, itens 3 e 4), rode o
  comando abaixo e remova o acesso em seguida. Use a imagem `postgres:18`: o
  `pg_dump` precisa ser da mesma versão do banco do Railway ou mais nova.

  ```powershell
  docker run --rm -v "${PWD}:/dados" postgres:18-alpine pg_dump -Fc -d "COLE_AQUI_A_DATABASE_PUBLIC_URL" -f /dados/backup.dump
  ```

### Limpeza do Jogo dos Animais e rollback

A migração `RemoverJogoDosAnimais` apaga do banco, uma única vez, o histórico de
sorteios dessa modalidade (tabelas `sorteios`, `rateios` e `proximos_concursos`).
Se a produção voltar para uma versão anterior (Rollback no Railway ou revert), a
versão antiga recarrega esses sorteios ao subir. Ao publicar de novo esta versão, a
migração já consta como aplicada e não roda outra vez. Nesse caso, rode no banco:

```sql
DELETE FROM sorteios WHERE loteria = 'JogoDosAnimais';
DELETE FROM rateios WHERE loteria = 'JogoDosAnimais';
DELETE FROM proximos_concursos WHERE loteria = 'JogoDosAnimais';
```

Antes do primeiro deploy desta versão, confira que nenhum concurso usa a modalidade:
`SELECT count(*) FROM concursos WHERE loteria = 'JogoDosAnimais';` deve dar 0.
