using ProjetoMetaMensagem.WebAPI.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ProjetoMetaMensagem.Data;
using ProjetoMetaMensagem.Data.Repositorios;
using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using ProjetoMetaMensagem.Dominio.Interfaces.Repositorios;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using ProjetoMetaMensagem.Dominio.UseCases.Auth.EsqueceuASenha;
using ProjetoMetaMensagem.Dominio.UseCases.Auth.Login;
using ProjetoMetaMensagem.Dominio.UseCases.Contato.AlteraContato;
using ProjetoMetaMensagem.Dominio.UseCases.Contato.CriaContato;
using ProjetoMetaMensagem.Dominio.UseCases.Contato.DeletaContato;
using ProjetoMetaMensagem.Dominio.UseCases.Contato.ObtemContato;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.AlteraEmpresa;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.CriaEmpresa;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.DeletaEmpresa;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.ObtemEmpresa;
using ProjetoMetaMensagem.Dominio.UseCases.Flows.CriaFlow;
using ProjetoMetaMensagem.Dominio.UseCases.Flows.ListaFlows;
using ProjetoMetaMensagem.Dominio.UseCases.Leads.ListaConversas;
using ProjetoMetaMensagem.Dominio.UseCases.Messages.CriarTemplateMeta;
using ProjetoMetaMensagem.Dominio.UseCases.Messages.EnviarMensagemMeta;
using ProjetoMetaMensagem.Dominio.UseCases.Messages.EnviarMensagemTemplateMeta;
using ProjetoMetaMensagem.Dominio.UseCases.Messages.EnviarMidiaMeta;
using ProjetoMetaMensagem.Dominio.UseCases.MensagemRecebida.ObtemMidia;
using ProjetoMetaMensagem.Dominio.UseCases.Numero.AlteraNumero;
using ProjetoMetaMensagem.Dominio.UseCases.Numero.CriaNumero;
using ProjetoMetaMensagem.Dominio.UseCases.Numero.DeletaNumero;
using ProjetoMetaMensagem.Dominio.UseCases.Numero.AtualizaNumeroMeta;
using ProjetoMetaMensagem.Dominio.UseCases.Numero.IniciaEmbeddedSignup;
using ProjetoMetaMensagem.Dominio.UseCases.Numero.AtivaCoexistencia;
using ProjetoMetaMensagem.Dominio.UseCases.Usuario.AlteraUsuario;
using ProjetoMetaMensagem.Dominio.UseCases.Usuario.CriaUsuario;
using ProjetoMetaMensagem.Dominio.UseCases.Usuario.DeletaUsuario;
using ProjetoMetaMensagem.Dominio.UseCases.Usuario.ObtemUsuario;
using ProjetoMetaMensagem.Servico.Configuration;
using ProjetoMetaMensagem.Servico.Email;
using MetaServiceImpl = ProjetoMetaMensagem.Servico.MetaService.MetaService;
using ProjetoMetaMensagem.Servico.Twilio;
using ProjetoMetaMensagem.Dominio.UseCases.Numero.ListarNumeros;
using ProjetoMetaMensagem.Dominio.UseCases.Template.AtualizaTemplate;
using ProjetoMetaMensagem.Dominio.UseCases.Template.CriaTemplate;
using ProjetoMetaMensagem.Dominio.UseCases.Template.DeletaTemplate;
using ProjetoMetaMensagem.Dominio.UseCases.Template.ListaTemplate;
using ProjetoMetaMensagem.Dominio.UseCases.Template.AtualizaTemplateMeta;
using ProjetoMetaMensagem.Dominio.UseCases.Template.ListaTemplateConexoes;
using ProjetoMetaMensagem.Dominio.UseCases.Template.CriaTemplateConexao;
using ProjetoMetaMensagem.Dominio.UseCases.Template.ExcluiTemplateConexao;
using ProjetoMetaMensagem.Dominio.UseCases.Template.UploadMidiaTemplate;
using ProjetoMetaMensagem.Dominio.UseCases.Messages.EnviarMensagemTemplateMetaLote;
using ProjetoMetaMensagem.Dominio.UseCases.Flows.AlteraFlow;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.AtualizaWabaId;
using ProjetoMetaMensagem.Dominio.UseCases.Contato.CriaContatoEmLote;
using ProjetoMetaMensagem.Servico.Flow;
using ProjetoMetaMensagem.Servico.Auth;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using ProjetoMetaMensagem.Dominio.UseCases.MensagemRecebida.ListaChatsAtivos;
using ProjetoMetaMensagem.Dominio.UseCases.MensagemRecebida.ListaMensagemRecebida;
using ProjetoMetaMensagem.Dominio.UseCases.MensagemRecebida.MarcarComoLida;
using ProjetoMetaMensagem.Dominio.UseCases.MensagemRecebida.AssumirConversa;
using ProjetoMetaMensagem.Dominio.UseCases.MensagemRecebida.DevolverAoBot;
using ProjetoMetaMensagem.Dominio.UseCases.Cobranca.ListaAssinaturas;
using ProjetoMetaMensagem.Dominio.UseCases.Cobranca.ProcessaEventoCakto;
using ProjetoMetaMensagem.Dominio.UseCases.Relatorio.ListaRelatorioMensagens;
using ProjetoMetaMensagem.Dominio.UseCases.Relatorio.ObtemRelatorioFinanceiro;
using ProjetoMetaMensagem.Dominio.UseCases.Relatorio.ObtemRelatorioEngajamento;
using ProjetoMetaMensagem.Dominio.UseCases.Relatorio.ObtemPrecoCategoria;
using ProjetoMetaMensagem.Dominio.UseCases.Relatorio.AtualizaPrecoCategoria;
using ProjetoMetaMensagem.Dominio.UseCases.IA.SugerirTexto;
using ProjetoMetaMensagem.WebAPI.Hubs;
using ProjetoMetaMensagem.Dominio.UseCases.Webhook.RecebeMensagemWebhook;
using ProjetoMetaMensagem.Servico.Campanha;
using ProjetoMetaMensagem.Servico.IA;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Hangfire;
using Hangfire.Dashboard;
using ProjetoMetaMensagem.WebAPI.Tarefas;
using ProjetoMetaMensagem.Dominio.Interfaces.Tarefas;

var builder = WebApplication.CreateBuilder(args);

// Render (como a maioria dos PaaS) termina o TLS na borda e repassa pro container em HTTP puro
// (ver ASPNETCORE_URLS=http://+:8080 no .dockerfile) -- sem isso, o app nao sabe que a requisicao
// original era HTTPS e UseHttpsRedirection() entraria em loop de redirecionamento infinito, porque
// internamente toda requisicao chega como HTTP. KnownNetworks/KnownProxies limpos porque o IP do
// proxy da Render nao e fixo/conhecido; como o container so e alcancavel atraves desse proxy,
// aceitar o header de qualquer origem aqui e o padrao recomendado para esse tipo de hospedagem.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

// A producao roda atras de Cloudflare -> Render (dois hops de proxy, confirmado pelo header
// "Server: cloudflare" nas respostas). CF-Connecting-IP e a fonte confiavel do IP real do
// cliente nesse caso -- a Cloudflare sempre sobrescreve esse header na borda, entao o cliente
// nao consegue forja-lo. Contar hops de X-Forwarded-For exigiria saber o numero exato de
// proxies na frente (variavel/desconhecido) e ainda seria falsificavel pelo proprio cliente
// antes de chegar na Cloudflare. Sem Cloudflare (dev local), cai no RemoteIpAddress normal.
static string ResolveClientIp(HttpContext context)
{
    var cfConnectingIp = context.Request.Headers["CF-Connecting-IP"].FirstOrDefault();
    return !string.IsNullOrEmpty(cfConnectingIp)
        ? cfConnectingIp
        : context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
}

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Limite global por IP -- rede de seguranca basica contra scraping/DoS sem atrapalhar uso normal.
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ResolveClientIp(context),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 100,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Login e "esqueci minha senha" sao alvo classico de forca bruta/enumeracao de email --
    // limite bem mais apertado, tambem por IP. O login hoje faz BCrypt.Verify sem nenhum lockout
    // ou contagem de tentativas, entao isso e a unica barreira contra tentativa exaustiva de senha.
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ResolveClientIp(context),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp",
        policy =>
        {
            // AllowAnyOrigin() nao pode ser combinado com AllowCredentials() (a negociacao do
            // SignalR manda credenciais) — o navegador rejeita Access-Control-Allow-Origin: '*'
            // quando credentials mode e 'include'. Por isso a lista explicita + AllowCredentials.
            // "127.0.0.1:4200" e distinto de "localhost:4200" pro navegador — o script
            // "start" do AngularContact sobe com --host=127.0.0.1, entao precisa dos dois.
            policy.WithOrigins("http://localhost:5173", "http://localhost:3000", "http://localhost:4200", "http://127.0.0.1:4200", "https://angularcontact.vercel.app", "https://contactsolution.com.br", "https://www.contactsolution.com.br")
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        });
});

// Add services to the container.

builder.Services.AddControllers(options =>
{
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter());
    options.Filters.Add<ProjetoMetaMensagem.WebAPI.Common.EmpresaAccessFilter>();
});
builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSignalR();

// JWT Authentication
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
// Sem fallback: um segredo hardcoded no codigo-fonte anula a assinatura do token
// (qualquer um com acesso ao repo poderia forjar um JWT valido). Falha no startup
// e melhor que subir "funcionando" com uma chave publica.
var secretKey = jwtSettings["SecretKey"]
    ?? throw new InvalidOperationException("JwtSettings:SecretKey nao configurado. Defina essa configuracao (appsettings ou variavel de ambiente) antes de iniciar a API.");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"] ?? "ProjetoMetaMensagem",
        ValidAudience = jwtSettings["Audience"] ?? "ProjetoMetaMensagemApp",
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
        ClockSkew = TimeSpan.Zero
    };

    // SignalR por WebSocket/SSE nao consegue mandar o cabecalho Authorization: o cliente manda
    // o JWT na query access_token. Aceito so no caminho do hub -- no resto da API um token em
    // URL acabaria em log/historico sem necessidade.
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var token = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/api/hubs"))
                context.Token = token;
            return Task.CompletedTask;
        }
    };
});

builder.Services.Configure<ApiWhatsappConnectionConfiguration>(builder.Configuration.GetSection("ApiWhatsappConnectionConfiguration"));

builder.Services.Configure<ApiWhatsappConnectionConfiguration>(builder.Configuration.GetSection("ApiWhatsappConnectionConfiguration"));

builder.Services.AddHttpClient<TwilioService>();

//mediator
builder.Services.AddScoped<IMediator, Mediator>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

//Banco
builder.Services.AddScoped<DbSession>();



//servicos
builder.Services.AddHttpClient<IWhatsappService, TwilioService>();
builder.Services.AddHttpClient<IMetaService, MetaServiceImpl>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.Configure<GeminiConfiguration>(builder.Configuration.GetSection("GeminiConfiguration"));
builder.Services.AddHttpClient<IGeminiService, GeminiService>();
// AddScoped, nao AddHttpClient: a classe consome IHttpClientFactory.CreateClient() diretamente
// (mesmo padrao do WebhookDispatcherService.cs), nao recebe HttpClient tipado no construtor.
builder.Services.AddScoped<IWebhookDispatcherService, ProjetoMetaMensagem.Servico.Webhook.WebhookDispatcherService>();

// Workers:Habilitados=false para rodar local apontando para o banco de producao: sem isso a
// maquina local processa a fila/agendamentos reais junto com o Render e regrava os jobs
// recorrentes do HangFire (que vivem nesse banco) com a config e o codigo locais.
var workersHabilitados = builder.Configuration.GetValue<bool?>("Workers:Habilitados") ?? true;

// Worker de disparo de campanhas agendadas. Estava implementado (CampanhaWorker.cs) mas nunca
// registrado aqui -- campanhas criadas via /api/campanha/incluir ficavam presas em "AGENDADA"
// para sempre, sem nenhum processo rodando pra efetivamente enviar as mensagens.
if (workersHabilitados)
    builder.Services.AddHostedService<CampanhaWorker>();

// Fila do disparo em massa da tela de Disparos (BD/62).
builder.Services.AddScoped<IDisparoLoteRepository, ProjetoMetaMensagem.Data.Repositorios.DisparoLoteRepository>();
builder.Services.AddScoped<ProjetoMetaMensagem.Dominio.Servicos.IProcessadorDisparoLote, ProjetoMetaMensagem.Dominio.Servicos.ProcessadorDisparoLote>();
if (workersHabilitados)
    builder.Services.AddHostedService<ProjetoMetaMensagem.Servico.DisparoLote.DisparoLoteWorker>();

// HangFire: cada Agendamento tem o proprio job recorrente, com o cron da recorrencia escolhida
// (ver AgendamentoTarefaAgendador e a sincronizacao mais abaixo, depois de app.Build()). Mesma
// connection string escolhida pelo DbSession (DEBUG local vs producao).
#if DEBUG
var connectionStringHangfire = builder.Configuration.GetConnectionString("ContactSolutionDB");
#else
var connectionStringHangfire = builder.Configuration.GetConnectionString("ContactProdDB");
#endif
builder.Services.AddHangfire(config => config.UseSqlServerStorage(connectionStringHangfire));
// Sem servidor o storage continua ativo: Enqueue ainda grava o job, que o servidor do Render executa.
if (workersHabilitados)
    builder.Services.AddHangfireServer();
// Hangfire.AspNetCore cria um IServiceScope proprio por execucao (dispensa
// IServiceScopeFactory manual); a tarefa so precisa estar registrada no container.
builder.Services.AddScoped<IAgendamentoMensagemTarefa, AgendamentoMensagemTarefa>();
builder.Services.AddScoped<IAgendamentoTarefaAgendador, AgendamentoTarefaAgendador>();

//Configura��es

builder.Services.Configure<GmailConfiguration>(
    builder.Configuration.GetSection("GmailConfig"));

// Token Service
builder.Services.AddScoped<ITokenService, TokenService>();

//repositorios

builder.Services.AddScoped<ICompaniesRepository, CompaniesRepository>();
builder.Services.AddScoped<IFlowsRepository, FlowsRepository>();
builder.Services.AddScoped<IConversationsRepository, ConversationsRepository>();
builder.Services.AddScoped<IEmpresaRepository, EmpresaRepository>();
builder.Services.AddScoped<IUsuarioRepository, UsuarioRepository>();
builder.Services.AddScoped<IContatoRepository, ContatoRepository>();
builder.Services.AddScoped<IPerfilRepository, PerfilRepository>();
builder.Services.AddScoped<IParametroRepository, ParametroRepository>();
builder.Services.AddScoped<ITemplateRepository, TemplateRepository>();
builder.Services.AddScoped<ITemplateConexaoRepository, TemplateConexaoRepository>();
builder.Services.AddScoped<INumeroRepository, NumeroRepository>();
builder.Services.AddScoped<IHistoricoDisparoRepository, HistoricoDisparoRepository>();
builder.Services.AddScoped<IFlowRepository, FlowRepository>();
builder.Services.AddScoped<ITagRepository, TagRepository>();
builder.Services.AddScoped<ICampanhaRepository, CampanhaRepository>();
builder.Services.AddScoped<IConversationStateRepository, ConversationStateRepository>();
builder.Services.AddScoped<IWebhookConfigRepository, WebhookConfigRepository>();
builder.Services.AddScoped<IProdutoRepository, ProdutoRepository>();
builder.Services.AddScoped<IPipelineRepository, PipelineRepository>();
builder.Services.AddScoped<IMensagemRecebidaRepository, MensagemRecebidaRepository>();
builder.Services.AddScoped<IRelatorioRepository, RelatorioRepository>();
builder.Services.AddScoped<IAssinaturaRepository, AssinaturaRepository>();
builder.Services.AddScoped<IOrigemLeadRepository, OrigemLeadRepository>();
builder.Services.AddScoped<IAgendamentoRepository, AgendamentoRepository>();
builder.Services.AddScoped<ICobrancaClienteRepository, CobrancaClienteRepository>();
builder.Services.AddScoped<IDadosBancariosEmpresaRepository, DadosBancariosEmpresaRepository>();
builder.Services.Configure<ProjetoMetaMensagem.Servico.Configuration.CriptografiaConfiguration>(
    builder.Configuration.GetSection("Criptografia"));
builder.Services.AddSingleton<ICriptografiaService, ProjetoMetaMensagem.Servico.Configuration.CriptografiaService>();
// Pix das cobrancas aos clientes. Cada empresa recebe na conta dela (Mercado Pago por OAuth ou
// subconta Asaas, com comissao para a plataforma) ou, sem esses dados, a cobranca e da Contact
// Solution no provedor ativo (Cobranca:Provedor) -- ver DestinoRecebimento.
// Singletons: guardam o HttpClient e o cache de customers.
builder.Services.Configure<ProjetoMetaMensagem.Servico.Configuration.AsaasConfiguration>(
    builder.Configuration.GetSection("Asaas"));
builder.Services.Configure<ProjetoMetaMensagem.Servico.Configuration.MercadoPagoConfiguration>(
    builder.Configuration.GetSection("MercadoPago"));
builder.Services.Configure<ProjetoMetaMensagem.Servico.Configuration.CobrancaConfiguration>(
    builder.Configuration.GetSection("Cobranca"));
builder.Services.AddSingleton<ProjetoMetaMensagem.Servico.Cobranca.AsaasPixService>();
// A mesma instancia nas duas interfaces: um HttpClient e um cache de customers so.
builder.Services.AddSingleton<IPixService>(sp => sp.GetRequiredService<ProjetoMetaMensagem.Servico.Cobranca.AsaasPixService>());
builder.Services.AddSingleton<IProvedorCobranca>(sp => sp.GetRequiredService<ProjetoMetaMensagem.Servico.Cobranca.AsaasPixService>());
builder.Services.AddSingleton<IProvedorCobranca, ProjetoMetaMensagem.Servico.Cobranca.MercadoPagoOrderService>();
builder.Services.AddSingleton<IProvedoresCobranca, ProjetoMetaMensagem.Servico.Cobranca.ProvedoresCobranca>();
builder.Services.AddSingleton<IMercadoPagoOAuth, ProjetoMetaMensagem.Servico.Cobranca.MercadoPagoOAuthService>();
builder.Services.AddScoped<ProjetoMetaMensagem.Dominio.Servicos.IRenovacaoContasMercadoPago, ProjetoMetaMensagem.Dominio.Servicos.RenovacaoContasMercadoPago>();
builder.Services.AddScoped<ProjetoMetaMensagem.Dominio.Servicos.IPreparadorCobrancaPix, ProjetoMetaMensagem.Dominio.Servicos.PreparadorCobrancaPix>();
builder.Services.AddScoped<ProjetoMetaMensagem.Dominio.Servicos.IBaixaCobrancaPix, ProjetoMetaMensagem.Dominio.Servicos.BaixaCobrancaPix>();
builder.Services.AddScoped<ProjetoMetaMensagem.Dominio.Servicos.IDisparoPorGatilho, ProjetoMetaMensagem.Dominio.Servicos.DisparoPorGatilho>();
builder.Services.AddScoped<INotificadorChat, ProjetoMetaMensagem.WebAPI.Hubs.NotificadorChat>();
builder.Services.AddScoped<INotificadorCobranca, ProjetoMetaMensagem.WebAPI.Hubs.NotificadorCobranca>();
builder.Services.Configure<ProjetoMetaMensagem.Servico.Configuration.MetaConversoesConfiguration>(
    builder.Configuration.GetSection("MetaConversoesConfiguration"));
// Mesma versao da Graph API do envio de mensagens: uma config so para trocar quando a Meta
// expirar a versao (a v19.0 fixa aqui ja tinha expirado em 21/05/2026).
builder.Services.AddHttpClient<IConversoesMetaService, ProjetoMetaMensagem.Servico.Meta.ConversoesMetaService>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["ApiWhatsappConnectionConfiguration:BaseUrl"]
        ?? "https://graph.facebook.com/v25.0/");
});
builder.Services.AddSingleton<IConfiguracaoOfertasCakto, ProjetoMetaMensagem.Servico.Cobranca.ConfiguracaoOfertasCakto>();
builder.Services.Configure<ProjetoMetaMensagem.Servico.Configuration.PlanosConfiguration>(
    builder.Configuration.GetSection("PlanosConfiguration"));
builder.Services.AddScoped<IOnboardingComercialService, ProjetoMetaMensagem.Servico.Cobranca.OnboardingComercialService>();
// Sequencia de nascer uma conta de cliente, compartilhada pelo webhook da Cakto e pelo
// cadastro interno feito pela equipe.
builder.Services.AddScoped<ICriacaoDeContaDeCliente, ProjetoMetaMensagem.Dominio.Servicos.CriacaoDeContaDeCliente>();
builder.Services.AddScoped<ICredenciaisMetaDaPlataforma, ProjetoMetaMensagem.Servico.Meta.CredenciaisMetaDaPlataforma>();

// Flow Orchestrator
builder.Services.AddScoped<IFlowOrchestratorService, FlowOrchestratorService>();

//Inje��o de depend�ncia de Mensagens e disparos do Core
// Todos os IRequestHandler do Dominio sao registrados por varredura automatica.
// Antes eram 85 linhas manuais, e esquecer uma so quebrava em runtime -- ver
// RegistroDeHandlers.cs e o teste que garante que nenhum comando fica sem handler.
builder.Services.AddHandlersDoDominio();


//Estrutura de Login e esqueci minha senha montada
builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();

//Registros de Empresas


//Registros de Usuario

//Registros de Numero

//Registros de Template


//Registros de Contato

//Registros de Mensagem

//Registros de Mensagem




//Registros de Convcrsations


// Registros de Tag
// Estes handlers existiam e estavam expostos por controllers, mas nunca foram registrados aqui --
// como o Mediator resolve por DI, todo endpoint dessas areas respondia 500 em runtime
// ("No service for type IRequestHandler<...>"), sem nunca falhar no build.

// Registros de Produto

// Registros de IA (assistente generico usado por Chats/Templates/Flows/Disparador)

// Registros de WebhookConfig

// Registros de Campanha

// Registros de Pipeline (CRM)

// Registros de Etapa do Pipeline

// Registros de Lead do Pipeline

var app = builder.Build();

// Precisa ser o primeiro middleware do pipeline: tudo que le esquema (https/http) ou IP do
// cliente abaixo (HSTS, HttpsRedirection, o RemoteIpAddress usado no rate limiter) depende
// do X-Forwarded-Proto/X-Forwarded-For ja terem sido aplicados a Request antes de chegar neles.
app.UseForwardedHeaders();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Projeto Meta Mensagem V1");
    // Se quiser que abra direto ao iniciar, deixe vazio.
    // Se preferir acessar via /swagger, comente a linha abaixo.
    c.RoutePrefix = string.Empty;
});



app.UseCors("AllowReactApp");

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
app.UseHttpsRedirection();

// Headers de seguranca basicos. CSP fica de fora de proposito: essa API so serve JSON (+
// Swagger), quem serve HTML pro usuario final e o Angular hospedado a parte -- um CSP aqui
// nao protegeria nada relevante e quebraria o Swagger UI (usa script/style inline).
app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    await next();
});

app.UseMiddleware<ProjetoMetaMensagem.WebAPI.Common.ValidacaoAssinaturaMetaMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

app.UseRateLimiter();

// Fora do pipeline JWT/EmpresaAccessFilter de proposito: e uma pagina HTML acessada direto
// no navegador (nao um endpoint MVC da SPA). Sem Basic Auth propria: a API ja fica atras da
// protecao de rede da nuvem (decisao do Igor), e o filtro padrao do HangFire
// (LocalRequestsOnlyAuthorizationFilter) bloquearia o acesso de fora -- por isso o array vazio,
// que libera geral em vez de barrar tudo que nao for localhost.
app.UseHangfireDashboard("/jobs", new DashboardOptions
{
    Authorization = Array.Empty<IDashboardAuthorizationFilter>()
});

// O antigo job unico "agendamento-scan" (varria a tabela a cada 5 min) chamava Executar() sem
// id e quebraria se continuasse no storage. Re-registrar os ativos na subida cobre agendamentos
// criados antes dos jobs por agendamento e qualquer job perdido entre o banco e o HangFire.
// Falha aqui so loga: a API tem que subir mesmo com o banco instavel.
if (!workersHabilitados)
{
    app.Logger.LogWarning("Workers:Habilitados=false: workers, servidor HangFire e registro de jobs recorrentes desligados nesta instancia.");
}
else
{
    RecurringJob.RemoveIfExists("agendamento-scan");
    try
    {
        using var escopo = app.Services.CreateScope();
        var unitOfWork = escopo.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var agendador = escopo.ServiceProvider.GetRequiredService<IAgendamentoTarefaAgendador>();
        var ativos = (await unitOfWork.Agendamento.ObterAtivos()).ToList();
        foreach (var agendamento in ativos)
            agendador.Registrar(agendamento);
        app.Logger.LogInformation("Jobs de agendamento sincronizados no HangFire: {Total} ativo(s).", ativos.Count);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao sincronizar os jobs de agendamento no HangFire.");
    }
}

// Rede de seguranca dos webhooks de pagamento: confere as cobrancas Pix pendentes (de qualquer
// provedor) e troca o Pix vencido por um com os juros do dia (ver BaixaCobrancaPix).
try
{
    if (workersHabilitados)
    {
        // Jobs anteriores: chamam o mesmo metodo e rodariam em dobro.
        RecurringJob.RemoveIfExists("baixa-pix-itau");
        RecurringJob.RemoveIfExists("baixa-pix-transfeera");
        RecurringJob.RemoveIfExists("baixa-pix-asaas");

        var intervaloPix = Math.Clamp(
            app.Configuration.GetValue<int?>("Asaas:IntervaloConsultaMinutos") ?? 10, 1, 59);
        RecurringJob.AddOrUpdate<ProjetoMetaMensagem.Dominio.Servicos.IBaixaCobrancaPix>(
            "baixa-pix",
            servico => servico.ConsultarPendentesAsync(),
            $"*/{intervaloPix} * * * *");

        // Autorizacao das contas Mercado Pago das empresas: renova antes dos 180 dias, 1x por dia
        // (11:00 UTC, fora do horario dos disparos de gatilho).
        RecurringJob.AddOrUpdate<ProjetoMetaMensagem.Dominio.Servicos.IRenovacaoContasMercadoPago>(
            "renova-contas-mercadopago",
            servico => servico.RenovarVencendoAsync(),
            "0 11 * * *");
    }

    // Qual provedor gera os Pix novos e se ele esta pronto, logo no boot.
    var provedores = app.Services.GetRequiredService<IProvedoresCobranca>();
    var mercadoPago = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ProjetoMetaMensagem.Servico.Configuration.MercadoPagoConfiguration>>().Value;
    try
    {
        var ativo = provedores.Ativo;
        app.Logger.LogInformation("Cobranca: Pix novos gerados pelo provedor {Provedor}.", ativo.Nome);
        if (ativo.Nome == ProvedorCobranca.MercadoPago)
        {
            if (!mercadoPago.Configurada)
                app.Logger.LogError("MercadoPago: sem MercadoPago:AccessToken, nenhum Pix sera gerado.");
            if (string.IsNullOrWhiteSpace(mercadoPago.WebhookSecret))
                app.Logger.LogWarning("MercadoPago: sem MercadoPago:WebhookSecret, o webhook aceita qualquer chamada (a baixa ainda reconsulta a order).");
            if (string.IsNullOrWhiteSpace(mercadoPago.EmailPagadorPadrao))
                app.Logger.LogWarning("MercadoPago: sem MercadoPago:EmailPagadorPadrao, contato sem e-mail nao recebe Pix.");
        }
        if (!mercadoPago.OAuthConfigurado)
            app.Logger.LogWarning("MercadoPago: sem MercadoPago:ClientId/ClientSecret, as empresas nao conseguem conectar a conta Mercado Pago (cobram pela conta da Contact Solution).");
    }
    catch (PixException ex)
    {
        app.Logger.LogError("Cobranca: {Erro}", ex.Message);
    }

    // O ambiente vem de appsettings.{Environment}.json ou de Asaas__Ambiente: no log de boot
    // fica claro qual conta (sandbox ou producao) esta instancia vai cobrar.
    var asaas = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ProjetoMetaMensagem.Servico.Configuration.AsaasConfiguration>>().Value;
    if (!asaas.Configurada)
        app.Logger.LogWarning("Asaas: sem Asaas:ApiKey, nenhum Pix sera gerado (ambiente {Ambiente}).", asaas.Ambiente);
    else if (asaas.ErroChaveDoAmbiente() is { } erroAmbiente)
        app.Logger.LogError("Asaas: {Erro} Os Pix vao falhar ate corrigir.", erroAmbiente);
    else
        app.Logger.LogInformation("Asaas: ambiente {Ambiente}, Pix gerados em {Url}.", asaas.Ambiente,
            asaas.Producao ? asaas.UrlApiProducao : asaas.UrlApiSandbox);
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Falha ao registrar o job de consulta dos Pix no HangFire.");
}

// Gatilho "atraso de pagamento" dos templates: uma passada por dia, 12:00 UTC (9h de Brasilia),
// pra o aviso nao chegar de madrugada.
if (workersHabilitados)
{
    try
    {
        RecurringJob.AddOrUpdate<ProjetoMetaMensagem.Dominio.Servicos.IDisparoPorGatilho>(
            "gatilho-atraso-pagamento",
            servico => servico.ProcessarAtrasosAsync(),
            "0 12 * * *");
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao registrar o job de gatilho de atraso de pagamento no HangFire.");
    }
}

app.MapControllers();
// O front conecta em `${environment.apiUrl}/hubs/chat`, e apiUrl ja inclui "/api" --
// sem o prefixo aqui, o negotiate batia 404 (rota nao existia onde o front chamava).
app.MapHub<ChatHub>("/api/hubs/chat");

app.Run();
