using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProjetoMetaMensagem.Data;
using ProjetoMetaMensagem.WebAPI.Common;

namespace ProjetoMetaMensagem.WebAPI.Controllers.Health
{
    // Responde se o banco desta instancia esta com todas as migrations do BD/ aplicadas.
    //
    // Existe porque nao ha controle de migrations no projeto: quando uma tabela ou coluna
    // ficava pra tras em producao, o sintoma aparecia longe da causa. Os caminhos de leitura
    // usam SELECT *, que ignora coluna faltante sem erro, entao a lista continuava carregando
    // normalmente e so o INSERT/UPDATE que nomeia a coluna quebrava -- as vezes engolido, como
    // no webhook de status, que responde 200 pra Meta mesmo tendo falhado por dentro.
    //
    // Fica num controller separado de proposito: o HealthController e [AllowAnonymous], e
    // AllowAnonymous no controller vence [Authorize] posto na action -- este endpoint acabaria
    // publico, entregando o mapa do banco pra qualquer um.
    [ApiController]
    [Authorize]
    public class EsquemaController : ControllerBase
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<EsquemaController> _logger;
        private readonly IConfiguration _configuration;

        // Mesmo motivo do HealthController: DbSession abre a conexao no construtor, entao
        // injetar direto faria a excecao estourar na resolucao de DI, antes do try/catch.
        public EsquemaController(IServiceProvider serviceProvider, ILogger<EsquemaController> logger, IConfiguration configuration)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
            _configuration = configuration;
        }

        // Diz quais configuracoes criticas EXISTEM no ambiente, nunca o valor delas.
        //
        // Existe por causa de um caso real: o AppSecret nao estava configurado em producao, o
        // middleware do webhook descartava todo payload da Meta e respondia 200, e a plataforma
        // passou 5 dias sem receber uma unica mensagem sem que nada parecesse quebrado. De fora
        // nao havia como distinguir "configurado e correto" de "ausente". Agora ha.
        [HttpGet("api/health/configuracao")]
        public IActionResult Configuracao()
        {
            if (!this.EhAdminDaPlataforma())
            {
                return StatusCode(403, new { mensagem = "Acesso restrito à operação da plataforma.", tipo = "Negocio" });
            }

            // So o booleano. Devolver tamanho ou prefixo ja ajudaria quem tentasse adivinhar.
            bool Existe(string chave) => !string.IsNullOrWhiteSpace(_configuration[chave]);

            var itens = new[]
            {
                new { chave = "ApiWhatsappConnectionConfiguration:AppSecret", configurado = Existe("ApiWhatsappConnectionConfiguration:AppSecret"), usadoPara = "Validar a assinatura do webhook da Meta. Sem isto, nenhuma mensagem recebida entra." },
                new { chave = "ApiWhatsappConnectionConfiguration:AppId", configurado = Existe("ApiWhatsappConnectionConfiguration:AppId"), usadoPara = "Trocar o codigo do \"Conectar ao WhatsApp\" (Embedded Signup) pelo token. Sem isto nenhuma empresa conecta o proprio numero." },
                new { chave = "ApiWhatsappConnectionConfiguration:AccessToken", configurado = Existe("ApiWhatsappConnectionConfiguration:AccessToken"), usadoPara = "Fallback de envio quando a empresa nao tem token proprio." },
                new { chave = "ApiWhatsappConnectionConfiguration:BaseUrl", configurado = Existe("ApiWhatsappConnectionConfiguration:BaseUrl"), usadoPara = "Endereco da Graph API da Meta." },
                new { chave = "JwtSettings:SecretKey", configurado = Existe("JwtSettings:SecretKey"), usadoPara = "Assinar o token de login. Sem isto a API nem sobe." },
                new { chave = "GeminiConfiguration:ApiKey", configurado = Existe("GeminiConfiguration:ApiKey"), usadoPara = "Assistente de IA. Sem isto so o assistente para de funcionar." },
                new { chave = "GmailConfig:SenhaApp", configurado = Existe("GmailConfig:SenhaApp"), usadoPara = "Envio de e-mail do sistema, como recuperacao de senha e acesso de cliente novo." },
                new { chave = "CaktoConfiguration:WebhookSecret", configurado = Existe("CaktoConfiguration:WebhookSecret"), usadoPara = "Validar o webhook de pagamento da Cakto. Sem isto, nenhuma conta de cliente novo e criada." },
                new { chave = "CaktoConfiguration:EmpresaOperacaoId", configurado = Existe("CaktoConfiguration:EmpresaOperacaoId"), usadoPara = "Conta da Contact Solution que recebe o comprador como contato e envia as boas-vindas." },
                new { chave = "CaktoConfiguration:TemplateBoasVindas", configurado = Existe("CaktoConfiguration:TemplateBoasVindas"), usadoPara = "Template aprovado enviado no WhatsApp assim que o cliente paga. Sem isto o contato e criado, mas nada e enviado." },
                new { chave = "MetaConversoesConfiguration:PixelId", configurado = Existe("MetaConversoesConfiguration:PixelId"), usadoPara = "Pixel que recebe as conversoes reportadas pelo servidor." },
                new { chave = "MetaConversoesConfiguration:AccessToken", configurado = Existe("MetaConversoesConfiguration:AccessToken"), usadoPara = "Token do Gerenciador de Eventos. Sem isto a Meta nunca sabe quais leads compraram, e o anuncio otimiza no escuro." },
                new { chave = "Asaas:ApiKey", configurado = Existe("Asaas:ApiKey"), usadoPara = "Gerar e dar baixa nos Pix do Asaas (provedor padrao de Cobranca:Provedor). Sem isto nenhum Pix sai pelo Asaas." },
                new { chave = "Asaas:WebhookToken", configurado = Existe("Asaas:WebhookToken"), usadoPara = "Validar o webhook de pagamento do Asaas. Sem isto o webhook aceita qualquer chamada (a baixa ainda reconsulta o Asaas)." },
                new { chave = "MercadoPago:AccessToken", configurado = Existe("MercadoPago:AccessToken"), usadoPara = "Gerar e consultar as orders Pix quando Cobranca:Provedor=MERCADOPAGO, e dar baixa nas ja geradas nele." },
                new { chave = "MercadoPago:WebhookSecret", configurado = Existe("MercadoPago:WebhookSecret"), usadoPara = "Validar a assinatura do webhook do Mercado Pago. Sem isto o webhook aceita qualquer chamada (a baixa ainda reconsulta a order)." },
                new { chave = "MercadoPago:EmailPagadorPadrao", configurado = Existe("MercadoPago:EmailPagadorPadrao"), usadoPara = "E-mail exigido pelo Mercado Pago quando o contato nao tem e-mail. Sem isto esses contatos nao recebem Pix." },
                new { chave = "MercadoPago:ClientId", configurado = Existe("MercadoPago:ClientId"), usadoPara = "App do OAuth: as empresas conectam a conta Mercado Pago delas. Sem isto todas cobram pela conta da Contact Solution." },
                new { chave = "MercadoPago:ClientSecret", configurado = Existe("MercadoPago:ClientSecret"), usadoPara = "App do OAuth (troca do code e renovacao dos tokens das empresas)." },
                new { chave = "Criptografia:Chave", configurado = Existe("Criptografia:Chave"), usadoPara = "Guardar a apiKey das subcontas Asaas. Sem isto nao da para criar subconta." },
            };

            var faltando = itens.Where(i => !i.configurado).Select(i => i.chave).ToList();

            // O Asaas so responde 401 para chave errada, sem dizer o motivo. Os erros comuns sao
            // de colagem no Render (sem o "$" inicial, espaco sobrando) ou ambiente trocado: o
            // formato da chave diz isso sem expor o valor.
            var chaveAsaas = _configuration["Asaas:ApiKey"] ?? string.Empty;
            var asaas = new
            {
                ambiente = _configuration["Asaas:Ambiente"] ?? "(vazio = SANDBOX)",
                chaveComecaComCifrao = chaveAsaas.StartsWith("$"),
                chaveDeProducao = chaveAsaas.TrimStart('$').StartsWith("aact_prod_"),
                chaveComEspacoOuQuebra = chaveAsaas != chaveAsaas.Trim(),
                tamanhoChave = chaveAsaas.Length,
                // Inicio do SHA-256: compara com a chave do arquivo local sem expor nenhum trecho dela.
                impressaoChave = chaveAsaas.Length == 0 ? null
                    : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(chaveAsaas)))[..8].ToLowerInvariant(),
                instanciaIniciadaEm = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToString("yyyy-MM-dd HH:mm:ss")
            };

            return Ok(new
            {
                tudoConfigurado = faltando.Count == 0,
                faltando,
                itens,
                asaas,
                provedorCobranca = _configuration["Cobranca:Provedor"] ?? "(vazio = ASAAS)",
                ambiente = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "desconhecido",
                horaServidor = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            });
        }

        private class ObjetoDoBanco
        {
            public string Tabela { get; set; } = string.Empty;
            public string? Coluna { get; set; }
        }

        [HttpGet("api/health/schema")]
        public async Task<IActionResult> Verificar()
        {
            // O mapa do banco so interessa a quem opera a plataforma, e nao ao admin do cliente.
            if (!this.EhAdminDaPlataforma())
            {
                return StatusCode(403, new { mensagem = "Acesso restrito à operação da plataforma.", tipo = "Negocio" });
            }

            List<ObjetoDoBanco> existentes;
            try
            {
                var session = _serviceProvider.GetRequiredService<DbSession>();

                // Uma consulta so: comparar em memoria sai mais barato que um EXISTS por item.
                var sql = @"
                    SELECT t.name AS Tabela, c.name AS Coluna
                    FROM sys.tables t
                    LEFT JOIN sys.columns c ON c.object_id = t.object_id";

                existentes = (await session.Connection.QueryAsync<ObjetoDoBanco>(sql)).ToList();
            }
            catch (Exception ex)
            {
                // Detalhe (servidor, base, credencial) fica so no log.
                _logger.LogError(ex, "Diagnostico de schema: falha ao consultar o banco");
                return StatusCode(503, new { banco = "indisponivel", tipo = "Servico" });
            }

            var tabelas = new HashSet<string>(existentes.Select(e => e.Tabela), StringComparer.OrdinalIgnoreCase);
            var colunas = new HashSet<string>(
                existentes.Where(e => e.Coluna != null).Select(e => $"{e.Tabela}.{e.Coluna}"),
                StringComparer.OrdinalIgnoreCase);

            bool Existe(EsquemaEsperado.Item item) => item.Coluna == null
                ? tabelas.Contains(item.Tabela)
                : colunas.Contains($"{item.Tabela}.{item.Coluna}");

            var porMigration = EsquemaEsperado.Itens
                .GroupBy(i => i.Migration)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g =>
                {
                    var faltando = g.Where(i => !Existe(i))
                        .Select(i => i.Coluna == null ? i.Tabela : $"{i.Tabela}.{i.Coluna}")
                        .ToList();

                    return new
                    {
                        migration = g.Key,
                        estado = faltando.Count == 0 ? "ok" : "FALTANDO",
                        faltando
                    };
                })
                .ToList();

            var pendentes = porMigration.Where(m => m.estado != "ok").Select(m => m.migration).ToList();

            return Ok(new
            {
                banco = "ok",
                tudoAplicado = pendentes.Count == 0,
                pendentes,
                migrations = porMigration,
                ambiente = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "desconhecido",
                horaServidor = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            });
        }

        // Aplica as migrations que ainda faltam, usando SQL fixo do codigo
        // (MigrationsPendentes) -- nunca comando vindo da requisicao.
        //
        // Existe porque aplicar migration dependia de alguem com acesso direto ao banco, e isso
        // travou o deploy varias vezes: firewall do Azure bloqueando o IP de quem ia rodar,
        // senha pendente de rotacao, ou simplesmente a pessoa nao estar disponivel. A API ja
        // alcanca o banco de dentro do Render, entao ela mesma resolve.
        //
        // Cada item so roda se a coluna/tabela ainda nao existir: chamar duas vezes e inofensivo.
        [HttpPost("api/health/aplicar-schema")]
        public async Task<IActionResult> AplicarSchema()
        {
            if (!this.EhAdminDaPlataforma())
            {
                return StatusCode(403, new { mensagem = "Acesso restrito à operação da plataforma.", tipo = "Negocio" });
            }

            DbSession session;
            List<ObjetoDoBanco> existentes;
            try
            {
                session = _serviceProvider.GetRequiredService<DbSession>();

                var sql = @"
                    SELECT t.name AS Tabela, c.name AS Coluna
                    FROM sys.tables t
                    LEFT JOIN sys.columns c ON c.object_id = t.object_id";

                existentes = (await session.Connection.QueryAsync<ObjetoDoBanco>(sql)).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Aplicacao de schema: falha ao consultar o banco");
                return StatusCode(503, new { banco = "indisponivel", tipo = "Servico" });
            }

            var tabelas = new HashSet<string>(existentes.Select(e => e.Tabela), StringComparer.OrdinalIgnoreCase);
            var colunas = new HashSet<string>(
                existentes.Where(e => e.Coluna != null).Select(e => $"{e.Tabela}.{e.Coluna}"),
                StringComparer.OrdinalIgnoreCase);

            bool JaExiste(MigrationsPendentes.Item item) => item.Coluna == null
                ? tabelas.Contains(item.Tabela)
                : colunas.Contains($"{item.Tabela}.{item.Coluna}");

            var aplicadas = new List<string>();
            var jaEstavam = new List<string>();
            var falhas = new List<object>();

            foreach (var item in MigrationsPendentes.Itens)
            {
                var alvo = item.Coluna == null ? item.Tabela : $"{item.Tabela}.{item.Coluna}";

                if (JaExiste(item))
                {
                    jaEstavam.Add($"{item.Migration} · {alvo}");
                    continue;
                }

                try
                {
                    await session.Connection.ExecuteAsync(item.Sql);
                    aplicadas.Add($"{item.Migration} · {alvo}");
                    _logger.LogWarning("Schema alterado pelo endpoint: {Migration} em {Alvo}", item.Migration, alvo);
                }
                catch (Exception ex)
                {
                    // Uma migration que falha nao pode impedir as outras de rodar: elas sao
                    // independentes entre si.
                    _logger.LogError(ex, "Falha ao aplicar {Migration} em {Alvo}", item.Migration, alvo);
                    falhas.Add(new { migration = item.Migration, alvo, erro = ex.Message });
                }
            }

            return Ok(new { aplicadas, jaEstavam, falhas });
        }
    }
}
