using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Repositorios;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using ProjetoMetaMensagem.Dominio.Servicos;
using ProjetoMetaMensagem.Dominio.UseCases.Flows.CriaFlow;
using ProjetoMetaMensagem.Servico.Configuration;
using ProjetoMetaMensagem.Servico.Flow;
using Xunit;

namespace ProjetoMetaMensagem.Testes;

// A etapa "Encerrar" nao encerrava. Visto no teste do Flow 7 (09/12):
//  A) o encadeamento atravessava o Encerrar -- o CriaFlowHandler liga todas as etapas em fila,
//     inclusive a que vem DEPOIS de um Encerrar, e o EncadearEtapasSemRespostaAsync seguia em
//     frente. Quem tocava "Quero a tabela" recebia a oferta e, em seguida, a pergunta do outro
//     caminho ("Claro! Sobre o quê?").
//  B) a conversa ficava parada no Encerrar sem ser finalizada, e a PROXIMA mensagem do cliente
//     era engolida so para fechar a conversa, sem resposta nenhuma.
// E a etapa "Passar para atendente" termina o flow entregando a conversa a uma pessoa.
public class EncerrarFlowTeste
{
    private const string OFERTA = "OFERTA DA TABELA";
    private const string SOBRE_O_QUE = "Claro! Sobre o quê?";
    private const string CONTEUDO = "O QUE VEM NA TABELA";
    private const string PAGAMENTO = "COMO PAGAR E RECEBER";
    private const string MENU = "Oi! Como posso te ajudar?";

    [Fact]
    public async Task Quero_a_tabela_recebe_so_a_oferta_e_a_conversa_termina()
    {
        var c = new Cenario();

        await c.Receber("oi");
        Assert.Equal(new[] { MENU }, c.EnviadasDesdeAUltima());

        await c.Receber("Quero a tabela");

        // Antes: OFERTA e, na sequencia, "Claro! Sobre o quê?" do caminho B.
        Assert.Equal(new[] { OFERTA }, c.EnviadasDesdeAUltima());
        Assert.True(c.Conversa.Finalizado);
        Assert.False(c.Conversa.AguardandoAtendente);
    }

    [Fact]
    public async Task O_que_vem_nela_recebe_so_o_conteudo_sem_a_mensagem_de_pagamento()
    {
        var c = new Cenario();

        await c.Receber("oi");
        await c.Receber("Tenho uma dúvida");
        Assert.Equal(new[] { MENU, SOBRE_O_QUE }, c.EnviadasDesdeAUltima());

        await c.Receber("O que vem nela?");

        // Antes: CONTEUDO e tambem PAGAMENTO (etapa 7, do outro botao).
        Assert.Equal(new[] { CONTEUDO }, c.EnviadasDesdeAUltima());
        Assert.True(c.Conversa.Finalizado);
    }

    [Fact]
    public async Task Mensagem_depois_do_encerrar_e_respondida_e_nao_engolida()
    {
        var c = new Cenario();
        await c.Receber("oi");
        await c.Receber("Quero a tabela");
        c.EnviadasDesdeAUltima();

        await c.Receber("Tenho uma dúvida");

        // A conversa anterior ja terminou no Encerrar: esta mensagem abre uma conversa nova.
        Assert.Equal(new[] { MENU }, c.EnviadasDesdeAUltima());
        Assert.Equal(2, c.Estados.Count);
        Assert.False(c.Conversa.Finalizado);
    }

    [Fact]
    public async Task Conversa_antiga_parada_num_encerrar_nao_engole_a_mensagem_nova()
    {
        // Dado legado: conversas que pararam num Encerrar antes da correcao continuam ativas no
        // banco (foi o "oi Tenho interesse" do contato Teste, engolido por uma conversa do
        // Flow 2 aberta desde 02/12).
        var c = new Cenario();
        var presa = c.SemearConversaAtivaEm(c.EncerrarDoCaminhoA);

        await c.Receber("oi Tenho interesse");

        Assert.True(presa.Finalizado);
        Assert.Equal(new[] { MENU }, c.EnviadasDesdeAUltima());
    }

    [Fact]
    public async Task Passar_para_atendente_termina_o_flow_aguardando_uma_pessoa()
    {
        var c = new Cenario(finalDoCaminhoB: "Passar para atendente");

        await c.Receber("oi");
        await c.Receber("Tenho uma dúvida");
        await c.Receber("O que vem nela?");

        Assert.Equal(new[] { MENU, SOBRE_O_QUE, CONTEUDO }, c.EnviadasDesdeAUltima());
        Assert.True(c.Conversa.AguardandoAtendente);
        Assert.False(c.Conversa.Finalizado);

        // A pergunta seguinte fica para a pessoa: o bot nao responde nem reinicia o flow.
        await c.Receber("e funciona sem forno?");
        Assert.Empty(c.EnviadasDesdeAUltima());
        Assert.Single(c.Estados);
    }

    [Fact]
    public async Task Passar_para_atendente_com_texto_envia_o_texto_antes_de_entregar()
    {
        var c = new Cenario(finalDoCaminhoB: "Passar para atendente", textoDoFinalB: "Já chamo alguém da equipe 🙋");

        await c.Receber("oi");
        await c.Receber("Tenho uma dúvida");
        await c.Receber("O que vem nela?");

        Assert.Equal(new[] { MENU, SOBRE_O_QUE, CONTEUDO, "Já chamo alguém da equipe 🙋" }, c.EnviadasDesdeAUltima());
        Assert.True(c.Conversa.AguardandoAtendente);
    }

    [Fact]
    public async Task Ao_criar_o_flow_o_encerrar_e_o_passar_para_atendente_nao_apontam_para_a_etapa_seguinte()
    {
        var gravadas = new List<FlowEtapa>();
        var uow = Falso<IUnitOfWork>.Criar(new()
        {
            ["BeginTransaction"] = _ => null,
            ["Commit"] = _ => null,
            ["Rollback"] = _ => null,
            ["get_Flow"] = _ => Falso<IFlowRepository>.Criar(new()
            {
                ["Incluir"] = _ => Task.CompletedTask,
                ["IncluirEtapa"] = a => { gravadas.Add((FlowEtapa)a[0]!); return Task.CompletedTask; }
            }),
        });
        var handler = new CriaFlowHandler(uow, NullLogger<CriaFlowHandler>.Instance);

        var resposta = await handler.Handle(new CriaFlowCommand
        {
            IdEmpresa = Guid.NewGuid(),
            Nome = "Interessados",
            GatilhoPalavraChave = "*",
            Etapas = new()
            {
                new() { Ordem = 1, TipoStep = "Capturar Input", MensagemPergunta = MENU, Botao1 = "Quero a tabela", Botao2 = "Tenho uma dúvida", OrdemDestinoB = 4 },
                new() { Ordem = 2, TipoStep = "Mensagem", MensagemPergunta = OFERTA },
                new() { Ordem = 3, TipoStep = "Encerrar" },
                new() { Ordem = 4, TipoStep = "Mensagem", MensagemPergunta = CONTEUDO },
                new() { Ordem = 5, TipoStep = "Passar para atendente" },
                new() { Ordem = 6, TipoStep = "Mensagem", MensagemPergunta = "orfa" },
            }
        });

        Assert.False(resposta.HasValidations, string.Join("; ", resposta.Erros.Select(e => e.Mensagem)));
        var porConteudo = gravadas.ToDictionary(e => e.NomeEtapa + "|" + e.ConteudoLivre);

        Assert.Null(porConteudo["Encerrar|"].ProximaEtapaId);
        Assert.Null(porConteudo["Passar para atendente|"].ProximaEtapaId);
        // As outras continuam encadeadas como antes.
        Assert.Equal(porConteudo["Encerrar|"].Id, porConteudo["Mensagem|" + OFERTA].ProximaEtapaId);
        Assert.Equal(porConteudo["Passar para atendente|"].Id, porConteudo["Mensagem|" + CONTEUDO].ProximaEtapaId);
    }

    // ------------------------------------------------------------------------------------------
    // Cenario: o Flow 7 "Interessados" em memoria, com o encadeamento que o CriaFlowHandler
    // gravava antes da correcao (cada etapa apontando para a seguinte, inclusive os Encerrar).
    //
    //   E1 Capturar Input  [Quero a tabela | Tenho uma dúvida]  -> E2, B -> E4
    //   E2 Mensagem OFERTA                                       -> E3
    //   E3 Encerrar                                              -> E4 (ligacao errada antiga)
    //   E4 Capturar Input  [O que vem nela? | Como pago e recebo?] -> E5, B -> E7
    //   E5 Mensagem CONTEUDO                                     -> E6
    //   E6 Encerrar (ou "Passar para atendente")                 -> E7 (ligacao errada antiga)
    //   E7 Mensagem PAGAMENTO                                    -> E8
    //   E8 Encerrar
    // ------------------------------------------------------------------------------------------
    private class Cenario
    {
        private static readonly Guid Empresa = Guid.NewGuid();
        private readonly Guid _contato = Guid.NewGuid();
        private readonly Dictionary<Guid, FlowEtapa> _etapas = new();
        private readonly FlowEtapa _inicial;
        private readonly List<string> _enviadas = new();
        private int _jaLidas;
        private readonly FlowOrchestratorService _servico;

        public List<ConversationState> Estados { get; } = new();
        public ConversationState Conversa => Estados.Last();
        public FlowEtapa EncerrarDoCaminhoA { get; }

        public Cenario(string finalDoCaminhoB = "Encerrar", string? textoDoFinalB = null)
        {
            var flow = new Flow { Id = Guid.NewGuid(), EmpresaId = Empresa, Nome = "Interessados", GatilhoInicial = "*,Tenho uma dúvida,Quero a tabela", Ativo = true };

            var e8 = Etapa(flow, "Encerrar", null);
            var e7 = Etapa(flow, "Mensagem", PAGAMENTO, e8);
            var e6 = Etapa(flow, finalDoCaminhoB, textoDoFinalB, e7);
            var e5 = Etapa(flow, "Mensagem", CONTEUDO, e6);
            var e4 = Etapa(flow, "Capturar Input", SOBRE_O_QUE, e5, e7, "O que vem nela?", "Como pago e recebo?");
            var e3 = Etapa(flow, "Encerrar", null, e4);
            var e2 = Etapa(flow, "Mensagem", OFERTA, e3);
            _inicial = Etapa(flow, "Capturar Input", MENU, e2, e4, "Quero a tabela", "Tenho uma dúvida");
            _inicial.EhEtapaInicial = true;
            EncerrarDoCaminhoA = e3;

            var uow = Falso<IUnitOfWork>.Criar(new()
            {
                ["BeginTransaction"] = _ => null,
                ["Commit"] = _ => null,
                ["Rollback"] = _ => null,
                ["get_ConversationState"] = _ => Falso<IConversationStateRepository>.Criar(new()
                {
                    ["TentarReservarProcessamento"] = _ => Task.FromResult(ResultadoReserva.Reservada),
                    ["LiberarProcessamento"] = _ => Task.CompletedTask,
                    ["ObterAtivaParaAtualizacao"] = _ => Task.FromResult(Estados.LastOrDefault(e => !e.Finalizado)),
                    ["Incluir"] = a => { var e = (ConversationState)a[0]!; if (e.Id == Guid.Empty) e.Id = Guid.NewGuid(); Estados.Add(e); return Task.CompletedTask; },
                    ["Atualizar"] = _ => Task.CompletedTask,
                }),
                ["get_Flow"] = _ => Falso<IFlowRepository>.Criar(new()
                {
                    ["ObterTodosPorEmpresaENumero"] = _ => Task.FromResult<IEnumerable<Flow>>(new[] { flow }),
                    ["ObterEtapaInicial"] = _ => Task.FromResult<FlowEtapa?>(_inicial),
                    ["ObterEtapaPorId"] = a => Task.FromResult(_etapas.GetValueOrDefault((Guid)a[0]!)),
                    // Mesma regra do SQL do FlowRepository.ObterProximaEtapa.
                    ["ObterProximaEtapa"] = a =>
                    {
                        var atual = _etapas.GetValueOrDefault((Guid)a[0]!);
                        var resposta = ((string?)a[1])?.Trim();
                        if (atual?.ProximaEtapaId == null) return Task.FromResult<FlowEtapa?>(null);
                        var casa = atual.GatilhoResposta == resposta || atual.GatilhoResposta == "Qualquer_Resposta";
                        return Task.FromResult(casa ? _etapas.GetValueOrDefault(atual.ProximaEtapaId.Value) : null);
                    },
                }),
                ["get_Empresa"] = _ => Falso<IEmpresaRepository>.Criar(new()
                {
                    ["ObterMetaAccessToken"] = _ => Task.FromResult<string?>("token"),
                    ["ObterPhoneNumberId"] = _ => Task.FromResult<string?>("phone"),
                }),
                ["get_HistoricoDisparo"] = _ => Falso<IHistoricoDisparoRepository>.Criar(new()
                {
                    ["Incluir"] = _ => Task.CompletedTask,
                }),
            });

            var meta = Falso<IMetaService>.Criar(new()
            {
                ["EnviarTextoLivreAsync"] = a => { _enviadas.Add((string)a[1]!); return Task.FromResult("wamid." + _enviadas.Count); },
                ["EnviarBotoesAsync"] = a => { _enviadas.Add((string)a[1]!); return Task.FromResult("wamid." + _enviadas.Count); },
            });
            var notificador = Falso<INotificadorChat>.Criar(new() { ["NotificarMensagemEnviadaAsync"] = _ => Task.CompletedTask });
            var pix = Falso<IPreparadorCobrancaPix>.Criar(new());

            _servico = new FlowOrchestratorService(uow, meta, NullLogger<FlowOrchestratorService>.Instance, notificador,
                Options.Create(new PlanosConfiguration()), pix);
        }

        private FlowEtapa Etapa(Flow flow, string nome, string? texto, FlowEtapa? proxima = null, FlowEtapa? proximaB = null, string? botao1 = null, string? botao2 = null)
        {
            var etapa = new FlowEtapa
            {
                Id = Guid.NewGuid(),
                FlowId = flow.Id,
                NomeEtapa = nome,
                ConteudoLivre = texto!,
                GatilhoResposta = nome == "Capturar Input" ? "Qualquer_Resposta" : "Avancar",
                ProximaEtapaId = proxima?.Id,
                ProximaEtapaIdB = proximaB?.Id,
                Botao1 = botao1,
                Botao2 = botao2,
            };
            _etapas[etapa.Id] = etapa;
            return etapa;
        }

        public ConversationState SemearConversaAtivaEm(FlowEtapa etapa)
        {
            var estado = new ConversationState
            {
                Id = Guid.NewGuid(), EmpresaId = Empresa, ContatoId = _contato,
                FlowId = etapa.FlowId, EtapaAtualId = etapa.Id, Variaveis = "{}", Finalizado = false
            };
            Estados.Add(estado);
            return estado;
        }

        public Task Receber(string texto) => _servico.ProcessarMensagem(Empresa, _contato, "5561988887777", texto);

        public string[] EnviadasDesdeAUltima()
        {
            var novas = _enviadas.Skip(_jaLidas).ToArray();
            _jaLidas = _enviadas.Count;
            return novas;
        }
    }

    private class Falso<T> : DispatchProxy where T : class
    {
        private Dictionary<string, Func<object?[], object?>> _membros = new();

        public static T Criar(Dictionary<string, Func<object?[], object?>> membros)
        {
            var proxy = Create<T, Falso<T>>();
            ((Falso<T>)(object)proxy)._membros = membros;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? metodo, object?[]? argumentos) =>
            _membros.TryGetValue(metodo!.Name, out var membro)
                ? membro(argumentos ?? Array.Empty<object?>())
                : throw new NotSupportedException($"{typeof(T).Name}.{metodo.Name} não definido no teste.");
    }
}
