# Publicação privada para um proprietário

O pacote privado exige `PrivateAccess__OwnerId`, recusa Development e Testing e exclui o catálogo e as telas demonstrativas da compilação. Cadastro, confirmação, reenvio, recuperação web, convites e administração de participantes ficam fechados. Histórico e autorização por espaço continuam ativos. Nenhuma conta existente é apagada. Um usuário com outro UUID perde o acesso mesmo com senha correta ou sessão anterior. A criação e a recuperação exigem acesso administrativo ao servidor. Quem controla o servidor controla os dados.

## Escolha de hospedagem

Estimativas mensais consultadas em 17/12/2026, sem impostos, câmbio, promoções, tráfego adicional ou serviços opcionais. Confirmar preço e disponibilidade antes de contratar. Todas as VPS abaixo permitem executar ASP.NET Core 10 e PostgreSQL 18 em Linux com disco persistente. O disco depende da existência do servidor.

| Alternativa | Preço base | Operação |
|---|---|---|
| [Hetzner CX23 na Alemanha ou Finlândia](https://docs.hetzner.com/general/infrastructure-and-availability/price-adjustment/) com [IPv4](https://docs.hetzner.com/general/infrastructure-and-availability/ipv4-pricing/) | € 5,49 + € 0,50 = € 5,99 ou US$ 6,49 + US$ 0,60 = US$ 7,09 | Recomendação. Uma VM para aplicação e PostgreSQL. Manutenção própria, dados na Europa e possível latência desde o Brasil. |
| [DigitalOcean Basic](https://www.digitalocean.com/pricing/droplets) | US$ 6 por 1 GiB ou US$ 12 por 2 GiB | Mesmo roteiro. 1 GiB tem menor preço em dólares, com pouca folga para aplicação, banco e cópia criptografada simultânea. |
| [AWS Lightsail Linux com IPv4](https://aws.amazon.com/lightsail/pricing/) | US$ 12 por 2 GB e 60 GB SSD | Preço fixo e painel simplificado. Banco e atualizações sob responsabilidade do operador. |
| [DigitalOcean com PostgreSQL gerenciado](https://docs.digitalocean.com/products/databases/postgresql/details/pricing/) | A partir de US$ 21 com VM de US$ 6 e banco de US$ 15 | Reduz manutenção do banco. Confirmar PostgreSQL 18 e adaptar o backup para conexão remota com CA do provedor. |

[Plano pessoal Tailscale](https://tailscale.com/pricing) gratuito para uso pessoal não comercial. [Backblaze B2](https://www.backblaze.com/cloud-storage/pricing) oferece os primeiros 10 GB de armazenamento gratuitos. Operações, tráfego e excedentes podem gerar cobranças. A estimativa da Hetzner considera o uso dessas franquias. Reservar espaço para crescimento. Domínio próprio e SMTP são dispensáveis. Se já houver máquina Linux sempre ligada, o mesmo desenho pode reduzir a mensalidade de hospedagem a zero, com energia, conectividade e disponibilidade por conta do proprietário.

## Preparar o pacote local

Em PowerShell 7.4+ na raiz, com SDK .NET 10 atualizado e dotnet-ef do manifesto, execute os testes com o PostgreSQL exclusivo indicado no [guia operacional](operacao.md). Use sessão limpa, sem credenciais de produção. Não herde AllowedHosts, PrivateAccess__OwnerId ou TrustedProxy do servidor. O host de teste usa localhost e também valida o modo colaborativo.

```powershell
dotnet restore
dotnet tool restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
./ops/PrivateRelease.ps1
```

O script cria em artifacts um ZIP versionado com o pacote dependente do runtime, SQL idempotente, permissões, conferência e unidades de serviço, além de um arquivo SHA-256 separado. Confira o resultado dos testes e revise o SQL. Conserve os dois arquivos e o hash em local confiável. Não copie a raiz do repositório, as bases de ensaio ou a pasta .local para o host.

## Instalação no servidor após autorização

Procedimento para Ubuntu Server 24.04 LTS x86-64 novo, systemd e um único cluster PostgreSQL 18 na porta 5432. Execute em Bash com sudo. Pare após qualquer falha. Não reutilize este roteiro de inicialização em um servidor com bancos ou arquivos de configuração existentes.

1. Ative MFA no provedor e no provedor de identidade do Tailscale. Escolha armazenamento criptografado, incluindo dados, swap e chaves. Se o disco da VM não oferecer a proteção necessária, monte armazenamento criptografado antes de criar o cluster. Use SSH com chave e firewall do provedor. Durante a preparação permita SSH apenas do IP administrativo. Não abra 80, 443, 5080 ou 5432 para a internet, inclusive em IPv6. Mantenha console de recuperação.
2. Instale [Tailscale para Linux](https://tailscale.com/download/linux), execute `sudo tailscale up`, autorize o servidor numa rede pessoal contendo apenas o proprietário e seus dispositivos aprovados. Habilite MagicDNS e certificados HTTPS. Use nome de máquina neutro, pois o DNS do certificado pode constar nos registros públicos de transparência. Limite a política da rede ao proprietário e às portas necessárias. Não compartilhe a máquina nem habilite Funnel. Teste SSH pelo IP privado antes de fechar a entrada pública de SSH.
3. Instale o [runtime ASP.NET Core 10](https://learn.microsoft.com/dotnet/core/install/linux-ubuntu-install) e [PostgreSQL 18](https://www.postgresql.org/download/linux/ubuntu/). Use os repositórios oficiais adequados à versão do sistema.

```bash
sudo apt update
sudo apt install -y software-properties-common postgresql-common unzip restic openssl
sudo add-apt-repository -y ppa:dotnet/backports
sudo /usr/share/postgresql-common/pgdg/apt.postgresql.org.sh
sudo apt update
sudo apt install -y aspnetcore-runtime-10.0 postgresql-18 postgresql-client-18
dotnet --list-runtimes
pg_lsclusters
sudo useradd --system --user-group --home-dir /var/lib/cuidados --shell /usr/sbin/nologin cuidados
sudo install -d -m 0755 /opt/cuidados/releases
sudo install -d -m 0750 -o root -g cuidados /etc/cuidados
sudo install -d -m 0700 -o cuidados -g cuidados /var/lib/cuidados/keys
```

4. Transfira apenas o ZIP aprovado e o checksum via SCP privado para a pasta do administrador. Substitua o valor de v pelo nome sem extensão. Compare com o hash da estação. Use um diretório de versão inédito e de propriedade de root. A conta do serviço não deve poder alterar o pacote ou o script de backup.

```bash
v=cuidados-AAAAMMDD-HHMMSS
sha256sum -c "$v.zip.sha256"
r="/opt/cuidados/releases/$v"
sudo mkdir "$r"
sudo unzip -q "$v.zip" -d "$r"
sudo chmod -R u=rwX,go=rX "$r"
sudo ln -s "$r" /opt/cuidados/current
```

### PostgreSQL persistente

O cluster fica fora do pacote, por padrão em /var/lib/postgresql/18/main. Confira com `sudo -u postgres psql -Atc 'SHOW data_directory'`. Use cluster exclusivo. Restrinja listen_addresses a 127.0.0.1. Mantenha autenticação peer local para administração e configure em pg_hba.conf, antes de regras TCP mais amplas, `hostssl cuidados cf_web 127.0.0.1/32 scram-sha-256` e em seguida `hostnossl cuidados cf_web 127.0.0.1/32 reject`. A aplicação exige VerifyFull. Para o servidor único, use certificado local dedicado com SAN do loopback e distribua apenas a parte pública ao cliente. Programe a renovação antes do vencimento.

```bash
sudo -u postgres openssl req -newkey rsa:3072 -nodes -x509 -days 365 -subj /CN=localhost \
  -addext 'subjectAltName=DNS:localhost,IP:127.0.0.1' \
  -keyout /var/lib/postgresql/cf.key -out /var/lib/postgresql/cf.crt
sudo chmod 0600 /var/lib/postgresql/cf.key
sudo install -m 0644 /var/lib/postgresql/cf.crt /etc/cuidados/pg.crt
sudo -u postgres psql -X -v ON_ERROR_STOP=1 <<'SQL'
ALTER SYSTEM SET listen_addresses = '127.0.0.1';
ALTER SYSTEM SET ssl = on;
ALTER SYSTEM SET ssl_cert_file = '/var/lib/postgresql/cf.crt';
ALTER SYSTEM SET ssl_key_file = '/var/lib/postgresql/cf.key';
SQL
sudo pg_ctlcluster 18 main restart
sudo -u postgres createuser --no-login cf_migrator
sudo -u postgres createuser --login --pwprompt cf_web
sudo -u postgres createdb -O cf_migrator cuidados
sudo -u postgres psql -X -d cuidados -v ON_ERROR_STOP=1 -c 'SET ROLE cf_migrator' -f "$r/schema.sql" -f "$r/ops/Grants.sql"
sudo -u postgres psql -X -d cuidados -v ON_ERROR_STOP=1 -f "$r/ops/Verify.sql"
```

Use senha aleatória de alta entropia para cf_web, guardada no cofre. Crie /etc/cuidados/web.pgpass com `sudoedit` e uma linha no formato `127.0.0.1:5432:cuidados:cf_web:SENHA_DO_COFRE`. Use, por exemplo, senha hexadecimal de 32 bytes para evitar escapes. Proteja o arquivo com `sudo chown cuidados:cuidados /etc/cuidados/web.pgpass` e `sudo chmod 0600 /etc/cuidados/web.pgpass`. Não forneça o papel migrador à aplicação. O banco novo não recebe histórico fictício.

### Identidade e HTTPS

Na instalação inicial copie o modelo com `sudo install -m 0600 "$r/ops/private/web.env.example" /etc/cuidados/web.env`. Edite via `sudoedit /etc/cuidados/web.env`. Substitua o DNS nos dois campos por aquele da máquina na rede Tailscale. Preencha PrivateAccess__OwnerId com o resultado de `cat /proc/sys/kernel/random/uuid`. Guarde o UUID. Para uma conta já existente use o Id exato do Identity confirmado, verificado em consulta administrativa privada, e pule owner-create. Nunca escolha a primeira linha automaticamente. Preserve banco, chaves e UUID em todas as atualizações.

```bash
sudo systemd-run --pty --wait --collect --uid=cuidados --gid=cuidados \
  -p EnvironmentFile=/etc/cuidados/web.env -p WorkingDirectory=/opt/cuidados/current/web \
  /usr/bin/dotnet CuidadosFinanceiros.Web.dll owner-create
sudo install -m 0644 "$r"/ops/private/cuidados*.service "$r"/ops/private/cuidados-backup.timer /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now cuidados.service
sudo tailscale serve --bg http://127.0.0.1:5080
sudo tailscale serve status
```

Informe seu e-mail e uma senha exclusiva gerada pelo cofre, com 12 a 128 caracteres. O comando local confirma administrativamente o endereço, cria o espaço pessoal em transação e recusa bases com usuários. Para recuperar a conta, pare o serviço, repita o comando systemd-run acima com owner-reset e o mesmo e-mail, depois reinicie o serviço. O Identity altera o selo de segurança. O programa não pede senha em argumento de processo.

O [Tailscale Serve](https://tailscale.com/docs/features/tailscale-serve) termina HTTPS na rede privada. Apenas o proxy de loopback é confiável. Visite a URL HTTPS exibida em um dispositivo autorizado. Verifique que /health/live e /health/ready retornam 200, que a raiz leva ao login e que /conta/cadastro, /convites/aceitar e /demonstracao devolvem 404. Teste também fora da rede privada, onde a página não deve abrir. Se receber 400 verifique Host e X-Forwarded-Proto. Preserve o bloqueio de HTTP. Verifique o login, logout, saldo inicial e persistência após reiniciar o serviço antes de registrar valores reais.

### Backup automático externo

Use um bucket S3 compatível privado com versionamento, credencial exclusiva restrita ao bucket e proteção contra exclusão independente do servidor. Preserve fora da máquina a senha do repositório, credenciais de recuperação, UUID, configuração protegida, certificados e pacotes. Não configure expiração de objetos individuais de um repositório Restic ativo. Revise a retenção por snapshots e os custos mensalmente. O script não apaga cópias.

1. Copie uma única vez o modelo `sudo install -m 0600 "$r/ops/private/backup.env.example" /etc/cuidados/backup.env`. Preencha pelo sudoedit o endpoint real, nome do bucket, chave e segredo de acesso. Use o formato da [documentação Restic para S3](https://restic.readthedocs.io/en/stable/030_preparing_a_new_repo.html). Grave em /etc/cuidados/restic.password uma senha forte independente do banco, acessível apenas a root, modo 0600. Use a mesma base no arquivo de backup e na conexão web.
2. Inicie o repositório somente se for novo. Use os comandos abaixo, verificando o resultado após cada um. A unidade lê uma credencial externa ao pacote. Não imprima o ambiente.

```bash
sudo systemd-run --wait --pipe --collect -p EnvironmentFile=/etc/cuidados/backup.env /usr/bin/restic init
sudo systemctl start cuidados-backup.service
sudo systemctl status cuidados-backup.service --no-pager
sudo systemd-run --wait --pipe --collect -p EnvironmentFile=/etc/cuidados/backup.env /usr/bin/restic snapshots --tag cuidados
sudo systemctl enable --now cuidados-backup.timer
systemctl list-timers cuidados-backup.timer
```

3. O timer dispara às 02h e 14h UTC, com atraso aleatório de até cinco minutos e recuperação de execução perdida. Falhas são repetidas após dez minutos. O serviço gera pg_dump custom pelo socket local em área temporária restrita, verifica o índice, cria checksum e envia dump, identificação da versão e chaves de Data Protection criptografados pelo Restic. Garanta espaço em /run para o dump e valide se o diretório de chaves contém XML após o primeiro login. Para volumes maiores use área temporária protegida dimensionada. Monitore o último snapshot remotamente e alerte antes de completar 24 h sem cópia válida. O timer sozinho não detecta perda do servidor.
4. Consulte erros com `sudo journalctl -u cuidados.service -u cuidados-backup.service --since today --no-pager`. A aplicação envia JSON a partir de Warning, com referência em erros inesperados. Restrinja o journal, defina rotação, preserve o filtro de logs SQL e não registre solicitações, consultas, tokens ou valores. Não encaminhe cópias dos logs sem revisão.

### Recuperação, atualização e rollback

- Antes de usar dados reais e trimestralmente, restaure em servidor isolado com PostgreSQL 18 e as mesmas definições de locale. Em terminal protegido, configure as mesmas variáveis Restic e execute `restic check --read-data`, depois `restic restore ID_DO_SNAPSHOT --target /caminho/novo`. Use snapshot confiável escolhido por data e versão. Localize database.dump, confira `sha256sum -c database.dump.sha256` na pasta correspondente e identifique version.txt. Crie uma base de nome inédito com `sudo -u postgres createdb -T template0 -O cf_migrator cuidados_recuperada`. Como administrador em Bash, a partir da pasta restaurada, execute `sudo -u postgres pg_restore --role=cf_migrator --single-transaction --exit-on-error --no-owner --no-acl -d cuidados_recuperada < database.dump`. Aplique Grants.sql como cf_migrator e Verify.sql na base nova. Compare contagens, saldos, faturas e associações. Recupere as chaves em diretório novo com dono cuidados e acesso exclusivo. Valide login, relatórios e prontidão com a versão correspondente antes de qualquer troca. Registre duração e idade da cópia. Meta de perda de até 24 h e retorno em até 4 h.
- Para atualizar, instale a nova versão em pasta separada conforme o passo 4, sem recriar current. Registre o destino antigo de `readlink -e /opt/cuidados/current`. Pare o serviço web para suspender escritas e workers. Execute o backup e confirme o snapshot remoto. Capture Verify.sql em área protegida e revise a sequência de migrations. Execute o comando de aplicação de schema.sql e Grants.sql apontando para a nova versão e base correta. Confira Verify.sql novamente. Em Bash use `sudo ln -s "$r" /opt/cuidados/next` seguido de `sudo mv -T /opt/cuidados/next /opt/cuidados/current` com next previamente inexistente. Atualize unidades se necessário, faça daemon-reload e inicie a aplicação. Verifique login, dados, HTTPS e timer. Preserve os arquivos de configuração e o diretório de chaves.
- Com esquema idêntico, volte o link à versão privada anterior pelo mesmo procedimento. Nunca exponha uma versão antiga com cadastro habilitado. Se o esquema mudou, mantenha o serviço parado e corrija progressivamente ou restaure em paralelo com o pacote compatível. Reconcilie escritas posteriores antes da troca. Ajuste a conexão, pgpass, pg_hba.conf, diretório de chaves e PGDATABASE do backup. Não execute Down automático nem sobrescreva a origem.

## Verificação local e limites

Compilação Release sem avisos, 38 testes no projeto unitário e 66 no de integração, incluindo PrivateHostingTests. PostgreSQL 18.7 com TLS, sete migrations após duas aplicações do SQL, modelo sem diferenças. O comando de criação com cf_web funcionou uma vez, recusou repetição e permitiu recuperação local. HSTS e encaminhamento HTTPS foram verificados em loopback com cabeçalhos simulados. O ensaio com Restic 0.20.0 em repositório local usou check --read-data e recuperou dump e chaves com hashes idênticos. A restauração em nova base preservou uma conta confirmada, um espaço e uma associação, sem operações demonstrativas.

O script Bash passou na verificação de sintaxe. O host Windows não tem systemd, WSL habilitado ou Docker Engine. O agendamento Linux, HTTPS real do Tailscale, firewall, cópia S3, alerta externo, restauração em volume representativo e teste de indisponibilidade ainda precisam de validação no destino. Nenhum serviço foi contratado, conectado ou publicado.
