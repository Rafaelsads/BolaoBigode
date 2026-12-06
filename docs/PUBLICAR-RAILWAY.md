# Publicar o Bolão no Bigode no Railway

O repositório já está pronto para o Railway: `Dockerfile` (com o Tesseract
para ler os extratos no Linux) e `railway.json` (build, verificação de saúde
em `/saude` e reinício automático). A cada push no `master`, o Railway publica
a nova versão sozinho.

Siga a ordem abaixo: o banco é criado e recebe os seus dados **antes** do
site subir pela primeira vez.

## 1. Criar o projeto e o banco

1. Entre em <https://railway.com> com a sua conta do GitHub.
2. **New Project** → **Deploy PostgreSQL**. Isso cria um projeto só com o banco.
3. Abra o serviço **Postgres** → aba **Variables** e copie o valor de
   `DATABASE_PUBLIC_URL` (vai ser usado no passo 2).

## 2. Levar os dados atuais para o Railway

No PowerShell, na pasta do repositório, com o banco local rodando
(`docker compose up -d`) e o app atualizado já executado uma vez em
desenvolvimento:

```powershell
# Cópia do banco local (sem as chaves de login de desenvolvimento)
docker exec bolaobigode-postgres pg_dump -U bolao -d bolao -Fc --exclude-table-data=data_protection_keys -f /tmp/bolao.dump
docker cp bolaobigode-postgres:/tmp/bolao.dump .\bolao.dump

# Restaura no Railway (cole a DATABASE_PUBLIC_URL entre as aspas)
docker run --rm -v "${PWD}:/dados" postgres:17-alpine pg_restore --clean --if-exists --no-owner --no-acl -d "COLE_AQUI_A_DATABASE_PUBLIC_URL" /dados/bolao.dump

# Apague a cópia local depois: ela tem os dados dos participantes
Remove-Item .\bolao.dump
```

Se aparecer um aviso sobre `transaction_timeout`, pode ignorar (acontece
quando o PostgreSQL do Railway é de versão anterior à 17).

> Começar sem dados? Pule este passo: na primeira execução o site cria as
> tabelas e carrega o histórico de sorteios sozinho.

## 3. Publicar o site

1. No projeto, **+ Create** (ou **+ New**) → **GitHub Repo** →
   `Rafaelsads/BolaoBigode`. O Railway encontra o `railway.json` e usa o
   `Dockerfile`.
2. No novo serviço → aba **Variables**, adicione:

   | Variável       | Valor                                             |
   |----------------|---------------------------------------------------|
   | `DATABASE_URL` | `${{Postgres.DATABASE_URL}}` (referência ao banco, pela rede interna) |
   | `Admin__Senha` | uma senha forte e nova para a área do administrador |

3. Aba **Settings** → **Networking** → **Generate Domain**. Se pedir a porta,
   informe **8080**. O endereço fica parecido com
   `bolaobigode-production.up.railway.app`.
4. Aguarde o deploy ficar verde (aba **Deployments**) e abra o endereço.

## 4. Conferir

- A página inicial mostra o concurso atual e os últimos resultados.
- **Admin** → entre com a senha do passo 3 e envie um extrato: os PIX devem
  aparecer para revisão.
- Depois de cada push no `master`, o login do administrador continua valendo
  (as chaves ficam no banco).

## Problemas comuns

| Sintoma | Causa provável |
|---|---|
| Deploy falha na verificação de saúde | Veja **Deployments → View logs**. "Connection string não configurada": falta `DATABASE_URL`. |
| Tela do admin diz "A senha de administrador não está configurada" | Falta `Admin__Senha`. |
| Site abre sem dados | O passo 2 não foi feito ou foi feito em outro banco. |

## Bom saber

- **Custos**: o Railway cobra pelo uso (CPU, memória e banco). Confira o plano
  e os limites atuais em <https://railway.com/pricing> e defina um limite de
  gasto em **Settings → Usage** do workspace.
- **O que fica público**: tudo o que a parte pública já mostra (participantes,
  valores, jogos, comprovantes, chave PIX e WhatsApp do `appsettings.json`).
  A administração exige a senha, e o login tem limite de 5 tentativas por minuto.
- **Backup**: o Railway faz backups do volume do banco conforme o plano; para
  ter uma cópia sua, repita o `pg_dump` do passo 2 apontando para a
  `DATABASE_PUBLIC_URL` do Railway.
