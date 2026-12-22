using Microsoft.Extensions.Logging.Abstractions;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Repositorios;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Servicos;
using ProjetoMetaMensagem.Dominio.UseCases.CobrancaCliente.AlteraAtivoCobrancaCliente;
using ProjetoMetaMensagem.Dominio.UseCases.CobrancaCliente.SimulaPagamentoSandbox;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.CriaSubcontaAsaas;
using ProjetoMetaMensagem.Dominio.UseCases.Messages.EnviarMensagemTemplateMetaLote;
using Xunit;

namespace ProjetoMetaMensagem.Testes;

// Cliente paga o Pix -> webhook do Asaas -> reconsulta -> cobranca PAGA -> tela avisada em
// tempo real. O corpo do webhook nunca basta: so a consulta ao Asaas da baixa.
public class BaixaCobrancaAsaasTeste
{
    [Fact]
    public async Task Webhook_de_Pix_pago_da_baixa_e_avisa_a_tela_da_empresa()
    {
        var cenario = new Cenario(statusNoAsaas: "RECEIVED");

        await cenario.Baixa.ProcessarWebhookAsync(new[] { cenario.Cobranca.Txid! });

        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
        Assert.Equal(405m, cenario.Cobranca.ValorPago);
        var aviso = Assert.Single(cenario.Notificador.Avisos);
        Assert.Equal((cenario.Cobranca.EmpresaId, cenario.Cobranca.Id, StatusCobrancaCliente.Paga), aviso);
    }

    [Fact]
    public async Task Webhook_sem_pagamento_confirmado_no_Asaas_nao_da_baixa()
    {
        var cenario = new Cenario(statusNoAsaas: "PENDING");

        await cenario.Baixa.ProcessarWebhookAsync(new[] { cenario.Cobranca.Txid! });

        Assert.Equal(StatusCobrancaCliente.Pendente, cenario.Cobranca.Status);
        Assert.Empty(cenario.Notificador.Avisos);
    }

    [Fact]
    public async Task Txid_desconhecido_e_ignorado()
    {
        var cenario = new Cenario(statusNoAsaas: "RECEIVED");

        await cenario.Baixa.ProcessarWebhookAsync(new[] { "outrotxid" });

        Assert.Equal(StatusCobrancaCliente.Pendente, cenario.Cobranca.Status);
        Assert.Empty(cenario.Pix.Consultas);
    }

    [Fact]
    public async Task Consulta_periodica_cancela_no_Asaas_o_Pix_vencido_quando_a_empresa_desligou_o_Pix()
    {
        var cenario = new Cenario(statusNoAsaas: "OVERDUE");
        cenario.Cobranca.PixExpiraEm = HorarioBrasilia.Agora().AddHours(-1);

        await cenario.Baixa.ConsultarPendentesAsync();

        Assert.Equal(new[] { cenario.Cobranca.PixIdExterno }, cenario.Pix.Canceladas);
        Assert.Empty(cenario.Pix.Criadas);
        Assert.Equal(StatusCobrancaCliente.Pendente, cenario.Cobranca.Status);
    }

    // --- Cobranca vencida continua pagavel: o Pix vencido vira outro com os juros do dia ---

    [Fact]
    public async Task Consulta_periodica_troca_o_Pix_vencido_por_outro_com_os_juros_do_dia_no_mesmo_link()
    {
        var cenario = new Cenario(statusNoAsaas: "OVERDUE", empresaComPix: true);
        var agora = HorarioBrasilia.Agora();
        cenario.Cobranca.DataVencimento = agora.Date.AddDays(-5);
        cenario.Cobranca.PixExpiraEm = agora.AddHours(-1);
        var txidOriginal = cenario.Cobranca.Txid;

        await cenario.Baixa.ConsultarPendentesAsync();

        Assert.Equal(new[] { "pay_123" }, cenario.Pix.Canceladas);
        Assert.Equal(413.78m, Assert.Single(cenario.Pix.Criadas).Valor); // 405 + multa 8,10 + juros 0,68 (5 dias)
        Assert.Equal("pay_novo", cenario.Cobranca.PixIdExterno);
        Assert.Equal(txidOriginal, cenario.Cobranca.Txid);
        Assert.True(cenario.Cobranca.PixExpiraEm > agora);
        Assert.Equal(1, cenario.Repositorio.PixAtualizados);
        Assert.True(cenario.Cobranca.Ativo);
        Assert.Equal(StatusCobrancaCliente.Pendente, cenario.Cobranca.Status);
    }

    [Fact]
    public async Task Pix_vencido_de_cobranca_inativa_e_cancelado_e_nao_renovado()
    {
        var cenario = new Cenario(statusNoAsaas: "OVERDUE", empresaComPix: true);
        cenario.Cobranca.Ativo = false;
        cenario.Cobranca.PixExpiraEm = HorarioBrasilia.Agora().AddHours(-1);

        await cenario.Baixa.ConsultarPendentesAsync();

        Assert.Equal(new[] { "pay_123" }, cenario.Pix.Canceladas);
        Assert.Empty(cenario.Pix.Criadas);
    }

    [Fact]
    public async Task Pix_vencido_de_contato_inativo_e_cancelado_e_nao_renovado()
    {
        var cenario = new Cenario(statusNoAsaas: "OVERDUE", empresaComPix: true);
        cenario.Contato.Ativo = false;
        cenario.Cobranca.PixExpiraEm = HorarioBrasilia.Agora().AddHours(-1);

        await cenario.Baixa.ConsultarPendentesAsync();

        Assert.Equal(new[] { "pay_123" }, cenario.Pix.Canceladas);
        Assert.Empty(cenario.Pix.Criadas);
    }

    [Fact]
    public async Task Pix_vencido_ha_poucos_minutos_ainda_nao_e_trocado()
    {
        var cenario = new Cenario(statusNoAsaas: "PENDING", empresaComPix: true);
        cenario.Cobranca.PixExpiraEm = HorarioBrasilia.Agora().AddMinutes(-10);

        await cenario.Baixa.ConsultarPendentesAsync();

        Assert.Empty(cenario.Pix.Canceladas);
        Assert.Empty(cenario.Pix.Criadas);
    }

    [Fact]
    public async Task Pix_vencido_pago_no_ultimo_minuto_da_baixa_e_nao_gera_outro()
    {
        var cenario = new Cenario(statusNoAsaas: "RECEIVED", empresaComPix: true);
        cenario.Cobranca.PixExpiraEm = HorarioBrasilia.Agora().AddHours(-1);

        await cenario.Baixa.ConsultarPendentesAsync();

        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
        Assert.Empty(cenario.Pix.Criadas);
        Assert.Empty(cenario.Pix.Canceladas);
    }

    [Fact]
    public async Task Contato_sem_CpfCnpj_gera_Pix_no_cliente_padrao_da_subconta()
    {
        var (pix, preparada) = await PrepararPara(cpfCnpj: null);

        Assert.True(preparada.TemPix, preparada.Erro);
        Assert.Equal(new PagadorPix("Clientes Sebrecon", "19183412000132", null), pix.Criadas.Single().Pagador);
        Assert.Equal("wal_sebrecon", pix.Criadas.Single().WalletIdRepasse);
    }

    [Fact]
    public async Task Contato_com_CpfCnpj_continua_sendo_o_cliente_da_cobranca()
    {
        var (pix, _) = await PrepararPara(cpfCnpj: "52998224725");

        Assert.Equal("52998224725", pix.Criadas.Single().Pagador.CpfCnpj);
        Assert.Equal(0, pix.ConsultasDeSubconta);
    }

    [Fact]
    public async Task Conta_Asaas_propria_usa_o_CNPJ_da_empresa_como_cliente_padrao()
    {
        // Carteira externa: o GET /accounts da plataforma nao a enxerga.
        var (pix, preparada) = await PrepararPara(cpfCnpj: null, carteiraExterna: true);

        Assert.True(preparada.TemPix, preparada.Erro);
        Assert.Equal(new PagadorPix("Clientes Sebrecon", "19183412000132", null), pix.Criadas.Single().Pagador);
        Assert.Equal("wal_sebrecon", pix.Criadas.Single().WalletIdRepasse);
        Assert.Equal(0, pix.ConsultasDeSubconta);
    }

    [Fact]
    public async Task Conta_Asaas_propria_sem_CNPJ_na_empresa_nao_gera_Pix()
    {
        var (pix, preparada) = await PrepararPara(cpfCnpj: null, carteiraExterna: true, cnpjEmpresa: "");

        Assert.False(preparada.TemPix);
        Assert.Contains("CNPJ", preparada.Erro);
        Assert.Empty(pix.Criadas);
    }

    [Fact]
    public async Task Recebimento_na_plataforma_gera_Pix_sem_split_mesmo_sem_subconta_e_comissao()
    {
        var (pix, preparada) = await PrepararPara(cpfCnpj: "52998224725", recebimentoNaPlataforma: true, semSubconta: true);

        Assert.True(preparada.TemPix, preparada.Erro);
        var criada = pix.Criadas.Single();
        Assert.Null(criada.WalletIdRepasse);
        Assert.Null(criada.ValorRepasse);
        Assert.True(preparada.Cobranca.RecebidaNaPlataforma);
        Assert.Null(preparada.Cobranca.ValorComissao);
        Assert.Null(preparada.Cobranca.ValorRepasse);
    }

    [Fact]
    public async Task Recebimento_na_plataforma_ignora_a_subconta_vinculada()
    {
        var (pix, preparada) = await PrepararPara(cpfCnpj: null, recebimentoNaPlataforma: true);

        Assert.True(preparada.TemPix, preparada.Erro);
        Assert.Null(pix.Criadas.Single().WalletIdRepasse);
        // Cliente padrao sai do cadastro da empresa, sem consultar a subconta.
        Assert.Equal(new PagadorPix("Clientes Sebrecon", "19183412000132", null), pix.Criadas.Single().Pagador);
        Assert.Equal(0, pix.ConsultasDeSubconta);
    }

    // CNPJ do seed Y03: sem o CNPJ real da empresa, contato sem documento nao tem cliente padrao.
    [Fact]
    public async Task Recebimento_na_plataforma_com_CNPJ_ficticio_nao_gera_Pix_para_contato_sem_documento()
    {
        var (pix, preparada) = await PrepararPara(cpfCnpj: null, recebimentoNaPlataforma: true, semSubconta: true, cnpjEmpresa: "00000000000100");

        Assert.False(preparada.TemPix);
        Assert.Contains("CNPJ", preparada.Erro);
        Assert.Empty(pix.Criadas);
    }

    [Fact]
    public async Task Com_subconta_o_Pix_continua_com_split()
    {
        var (_, preparada) = await PrepararPara(cpfCnpj: "52998224725");

        Assert.False(preparada.Cobranca.RecebidaNaPlataforma);
        Assert.Equal(3.50m, preparada.Cobranca.ValorComissao);
    }

    [Fact]
    public async Task Contato_sem_dados_de_cobranca_nao_gera_Pix()
    {
        var (pix, preparada) = await PrepararPara(cpfCnpj: "52998224725", semJuros: true);

        Assert.False(preparada.TemPix);
        Assert.Contains("juros", preparada.Erro);
        Assert.Empty(pix.Criadas);
    }

    [Fact]
    public async Task Simular_pagamento_no_sandbox_paga_no_Asaas_e_ja_da_baixa()
    {
        var cenario = new Cenario(statusNoAsaas: "PENDING");

        var resposta = await cenario.SimularPagamento();

        Assert.Equal(new[] { "pay_123" }, cenario.Pix.PagamentosSimulados);
        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
        Assert.Equal(StatusCobrancaCliente.Paga, resposta.Value.Status);
        Assert.Single(cenario.Notificador.Avisos);
    }

    [Fact]
    public async Task Simular_pagamento_e_recusado_com_o_Asaas_em_producao()
    {
        var cenario = new Cenario(statusNoAsaas: "PENDING");
        cenario.Pix.Sandbox = false;

        var resposta = await cenario.SimularPagamento();

        Assert.True(resposta.HasValidations);
        Assert.Empty(cenario.Pix.PagamentosSimulados);
        Assert.Equal(StatusCobrancaCliente.Pendente, cenario.Cobranca.Status);
    }

    [Fact]
    public async Task Simular_pagamento_de_cobranca_ja_paga_nao_chama_o_Asaas()
    {
        var cenario = new Cenario(statusNoAsaas: "RECEIVED");
        cenario.Cobranca.Status = StatusCobrancaCliente.Paga;

        var resposta = await cenario.SimularPagamento();

        Assert.True(resposta.HasValidations);
        Assert.Empty(cenario.Pix.PagamentosSimulados);
    }

    // --- Mercado Pago como provedor ativo (Asaas de reserva) ---

    [Fact]
    public async Task Mercado_Pago_gera_a_order_sem_split_e_sem_exigir_subconta_nem_comissao()
    {
        var mp = new MercadoPagoFalso("action_required");

        var (asaas, preparada) = await PrepararPara(cpfCnpj: null, semSubconta: true, ativo: mp, email: "maria@exemplo.com");

        Assert.True(preparada.TemPix, preparada.Erro);
        var criada = Assert.Single(mp.Criadas);
        Assert.Null(criada.WalletIdRepasse);
        Assert.Equal(405m, criada.Valor);
        // Sem documento do contato: nada de cliente padrao da empresa, so o e-mail dele.
        Assert.Equal("", criada.Pagador.CpfCnpj);
        Assert.Equal("maria@exemplo.com", criada.Pagador.Email);
        Assert.Empty(asaas.Criadas);
        Assert.Equal(0, asaas.ConsultasDeSubconta);

        Assert.Equal(ProvedorCobranca.MercadoPago, preparada.Cobranca.Provedor);
        Assert.Equal("ORD_NOVA", preparada.Cobranca.PixIdExterno);
        Assert.Equal("https://www.mercadopago.com.br/payments/1/ticket", preparada.Cobranca.LinkPagamentoExterno);
        Assert.True(preparada.Cobranca.RecebidaNaPlataforma);
        Assert.Null(preparada.Cobranca.ValorRepasse);
        // O link enviado no WhatsApp continua sendo a nossa pagina (botao do template aprovado).
        Assert.Equal($"https://teste/pix/{preparada.Cobranca.Txid}", preparada.LinkPagamento);
    }

    [Fact]
    public async Task Webhook_do_Mercado_Pago_da_baixa_reconsultando_a_order()
    {
        var mp = new MercadoPagoFalso("processed");
        var cenario = new Cenario(statusNoAsaas: "PENDING", ativo: mp, provedorDaCobranca: ProvedorCobranca.MercadoPago);

        await cenario.Baixa.ProcessarWebhookAsync(new[] { cenario.Cobranca.Txid! });

        Assert.Equal(new[] { "pay_123" }, mp.Consultas);
        Assert.Empty(cenario.Pix.Consultas);
        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
        Assert.Equal(405m, cenario.Cobranca.ValorPago);
    }

    [Fact]
    public async Task Order_ainda_aguardando_Pix_nao_da_baixa()
    {
        var mp = new MercadoPagoFalso("action_required");
        var cenario = new Cenario(statusNoAsaas: "PENDING", ativo: mp, provedorDaCobranca: ProvedorCobranca.MercadoPago);

        await cenario.Baixa.ProcessarWebhookAsync(new[] { cenario.Cobranca.Txid! });

        Assert.Equal(StatusCobrancaCliente.Pendente, cenario.Cobranca.Status);
        Assert.Empty(cenario.Notificador.Avisos);
    }

    [Fact]
    public async Task Cobranca_antiga_do_Asaas_continua_sendo_baixada_no_Asaas_com_Mercado_Pago_ativo()
    {
        var mp = new MercadoPagoFalso("processed");
        var cenario = new Cenario(statusNoAsaas: "RECEIVED", ativo: mp, provedorDaCobranca: null);

        await cenario.Baixa.ProcessarWebhookAsync(new[] { cenario.Cobranca.Txid! });

        Assert.Equal(new[] { "pay_123" }, cenario.Pix.Consultas);
        Assert.Empty(mp.Consultas);
        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
    }

    [Fact]
    public async Task Order_expirada_sem_pagamento_e_cancelada_no_Mercado_Pago()
    {
        var mp = new MercadoPagoFalso("action_required");
        var cenario = new Cenario(statusNoAsaas: "PENDING", ativo: mp, provedorDaCobranca: ProvedorCobranca.MercadoPago);
        cenario.Cobranca.PixExpiraEm = HorarioBrasilia.Agora().AddHours(-1);

        await cenario.Baixa.ConsultarPendentesAsync();

        Assert.Equal(new[] { "pay_123" }, mp.Canceladas);
        Assert.Empty(cenario.Pix.Canceladas);
    }

    [Fact]
    public async Task Simular_pagamento_nao_vale_para_order_do_Mercado_Pago()
    {
        var mp = new MercadoPagoFalso("action_required");
        var cenario = new Cenario(statusNoAsaas: "PENDING", ativo: mp, provedorDaCobranca: ProvedorCobranca.MercadoPago);

        var resposta = await cenario.SimularPagamento();

        Assert.True(resposta.HasValidations);
        Assert.Empty(cenario.Pix.PagamentosSimulados);
    }

    // --- Cobranca para terceiro: conta da empresa recebe, a plataforma fica com a comissao ---

    [Fact]
    public async Task Empresa_com_Mercado_Pago_conectado_e_comissao_cobra_em_nome_dela_e_a_plataforma_so_fica_com_a_comissao()
    {
        var mp = new MercadoPagoFalso("action_required");

        var (asaas, preparada) = await PrepararPara(cpfCnpj: "52998224725", email: "maria@exemplo.com",
            ajustar: ContaMercadoPagoConectada, outros: mp);

        Assert.True(preparada.TemPix, preparada.Erro);
        var criada = Assert.Single(mp.Criadas);
        Assert.Equal("APP_USR-da-empresa", criada.TokenConta);
        Assert.Equal(40.50m, criada.Comissao);        // 10% de 405
        Assert.Null(criada.WalletIdRepasse);
        Assert.Empty(asaas.Criadas);

        Assert.Equal(ProvedorCobranca.MercadoPago, preparada.Cobranca.Provedor);
        Assert.False(preparada.Cobranca.RecebidaNaPlataforma);
        Assert.Equal(40.50m, preparada.Cobranca.ValorComissao);
        Assert.Equal(364.50m, preparada.Cobranca.ValorRepasse);
    }

    [Fact]
    public async Task Empresa_sem_comissao_definida_cobra_pela_conta_da_Contact_Solution()
    {
        var mp = new MercadoPagoFalso("action_required");

        var (_, preparada) = await PrepararPara(cpfCnpj: "52998224725", email: "maria@exemplo.com", ativo: mp,
            ajustar: d => { ContaMercadoPagoConectada(d); d.ComissaoTipo = null; d.ComissaoValor = null; });

        var criada = Assert.Single(mp.Criadas);
        Assert.Null(criada.TokenConta);
        Assert.Null(criada.Comissao);
        Assert.True(preparada.Cobranca.RecebidaNaPlataforma);
    }

    [Fact]
    public async Task Autorizacao_do_Mercado_Pago_vencida_cobra_pela_conta_da_Contact_Solution()
    {
        var mp = new MercadoPagoFalso("action_required");

        var (_, preparada) = await PrepararPara(cpfCnpj: "52998224725", email: "maria@exemplo.com", ativo: mp,
            ajustar: d => { ContaMercadoPagoConectada(d); d.MercadoPagoTokenExpiraEm = new DateTime(2026, 10, 1); });

        Assert.Null(Assert.Single(mp.Criadas).TokenConta);
        Assert.True(preparada.Cobranca.RecebidaNaPlataforma);
    }

    [Fact]
    public async Task So_a_conta_escolhida_vale_Asaas_escolhido_sem_subconta_nao_usa_o_Mercado_Pago_conectado()
    {
        var mp = new MercadoPagoFalso("action_required");

        var (_, preparada) = await PrepararPara(cpfCnpj: "52998224725", email: "maria@exemplo.com", ativo: mp, semSubconta: true,
            ajustar: d => { ContaMercadoPagoConectada(d); d.ProvedorRecebimento = ProvedorCobranca.Asaas; });

        Assert.Null(Assert.Single(mp.Criadas).TokenConta);
        Assert.True(preparada.Cobranca.RecebidaNaPlataforma);
    }

    [Fact]
    public async Task Baixa_de_order_feita_na_conta_da_empresa_consulta_com_o_token_dela()
    {
        var mp = new MercadoPagoFalso("processed");
        var dados = new DadosBancariosEmpresa { EmpresaId = Guid.NewGuid() };
        ContaMercadoPagoConectada(dados);
        var cenario = new Cenario(statusNoAsaas: "PENDING", ativo: mp, provedorDaCobranca: ProvedorCobranca.MercadoPago, dadosDaEmpresa: dados);

        await cenario.Baixa.ProcessarWebhookAsync(new[] { cenario.Cobranca.Txid! });

        Assert.Equal(new string?[] { "APP_USR-da-empresa" }, mp.TokensUsados);
        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
    }

    [Fact]
    public async Task Baixa_de_order_da_Contact_Solution_consulta_com_o_token_da_plataforma()
    {
        var mp = new MercadoPagoFalso("processed");
        var cenario = new Cenario(statusNoAsaas: "PENDING", ativo: mp, provedorDaCobranca: ProvedorCobranca.MercadoPago);

        await cenario.Baixa.ProcessarWebhookAsync(new[] { cenario.Cobranca.Txid! });

        Assert.Equal(new string?[] { null }, mp.TokensUsados);
    }

    // --- Recorrencia: a mesma cobranca volta ao cliente, com Pix pagavel ---

    [Fact]
    public async Task Recorrencia_com_Pix_ainda_valido_reaproveita_o_mesmo_Pix()
    {
        var (pix, repositorio, cobranca, preparada) = await GarantirPix("PENDING", new DateTime(2026, 10, 26, 23, 59, 59));

        Assert.Null(preparada.Erro);
        Assert.Equal("pay_antigo", cobranca.PixIdExterno);
        Assert.Equal($"https://teste/pix/{cobranca.Txid}", preparada.LinkPagamento);
        Assert.Empty(pix.Criadas);
        Assert.Empty(pix.Consultas);
        Assert.Equal(0, repositorio.PixAtualizados);
    }

    [Fact]
    public async Task Recorrencia_com_Pix_vencido_cancela_o_antigo_e_gera_outro_com_encargos_na_mesma_cobranca()
    {
        var (pix, repositorio, cobranca, preparada) = await GarantirPix("PENDING", new DateTime(2026, 10, 20, 23, 59, 59));
        var txidOriginal = CobrancaCliente.TxidDe(cobranca.Id);

        Assert.Null(preparada.Erro);
        Assert.Equal(new[] { "pay_antigo" }, pix.Canceladas);
        Assert.Equal(413.78m, Assert.Single(pix.Criadas).Valor); // 405 + multa 8,10 + juros 0,68 (5 dias)
        Assert.Null(pix.Criadas.Single().WalletIdRepasse);
        Assert.Equal("pay_novo", cobranca.PixIdExterno);
        Assert.Equal(txidOriginal, cobranca.Txid);
        Assert.Equal(405m, cobranca.Valor);
        Assert.Equal(new DateTime(2026, 10, 25, 23, 59, 59), cobranca.PixExpiraEm);
        Assert.Equal(1, repositorio.PixAtualizados);
    }

    [Fact]
    public async Task Recorrencia_de_Pix_ja_pago_da_baixa_e_nao_gera_outro()
    {
        var (pix, repositorio, cobranca, preparada) = await GarantirPix("RECEIVED", new DateTime(2026, 10, 20, 23, 59, 59));

        Assert.Contains("já pagou", preparada.Erro);
        Assert.Equal(StatusCobrancaCliente.Paga, cobranca.Status);
        Assert.Empty(pix.Criadas);
        Assert.Empty(pix.Canceladas);
        Assert.Equal(0, repositorio.PixAtualizados);
    }

    [Fact]
    public async Task Recorrencia_sem_conseguir_cancelar_o_Pix_antigo_nao_deixa_dois_pagaveis()
    {
        var (pix, repositorio, _, preparada) = await GarantirPix("PENDING", new DateTime(2026, 10, 20, 23, 59, 59),
            erroAoCancelar: new PixException("Asaas fora do ar", 500));

        Assert.Contains("Asaas fora do ar", preparada.Erro);
        Assert.Empty(pix.Criadas);
        Assert.Equal(0, repositorio.PixAtualizados);
    }

    [Fact]
    public async Task Recorrencia_com_Pix_antigo_ja_removido_no_provedor_gera_outro()
    {
        var (pix, repositorio, _, preparada) = await GarantirPix("PENDING", new DateTime(2026, 10, 20, 23, 59, 59),
            erroAoCancelar: new PixException("não encontrada", 404));

        Assert.Null(preparada.Erro);
        Assert.Single(pix.Criadas);
        Assert.Equal(1, repositorio.PixAtualizados);
    }

    [Fact]
    public async Task Recorrencia_sem_Pix_ativo_na_empresa_nao_gera_Pix()
    {
        var (pix, _, _, preparada) = await GarantirPix("PENDING", new DateTime(2026, 10, 20, 23, 59, 59), pixAtivo: false);

        Assert.Contains("Pix ativa", preparada.Erro);
        Assert.Empty(pix.Canceladas);
        Assert.Empty(pix.Criadas);
    }

    // --- Depois da recorrencia a cobranca fica gravada como VENCIDA, e continua pagavel ---

    [Fact]
    public async Task Cobranca_marcada_como_vencida_continua_dando_baixa_quando_o_cliente_paga()
    {
        var cenario = new Cenario(statusNoAsaas: "RECEIVED");
        cenario.Cobranca.Status = StatusCobrancaCliente.Vencida;

        await cenario.Baixa.ProcessarWebhookAsync(new[] { cenario.Cobranca.Txid! });

        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
        Assert.Single(cenario.Notificador.Avisos);
    }

    // --- Inativar cobranca: sai da tela sem deixar um Pix pagavel para tras ---

    [Fact]
    public async Task Inativar_cobranca_em_aberto_cancela_o_Pix_e_tira_da_pagina_de_pagamento()
    {
        var cenario = new Cenario(statusNoAsaas: "PENDING");

        var resultado = await cenario.AlterarAtivo(false);

        Assert.False(resultado.HasValidations);
        Assert.False(cenario.Cobranca.Ativo);
        Assert.Equal(new[] { "pay_123" }, cenario.Pix.Canceladas);
        Assert.True(cenario.Cobranca.PixExpiraEm <= HorarioBrasilia.Agora());
        Assert.Equal(StatusCobrancaCliente.Pendente, cenario.Cobranca.Status);
    }

    [Fact]
    public async Task Inativar_cobranca_que_o_cliente_ja_pagou_da_baixa_e_nao_inativa()
    {
        var cenario = new Cenario(statusNoAsaas: "RECEIVED");

        var resultado = await cenario.AlterarAtivo(false);

        Assert.True(resultado.HasValidations);
        Assert.Contains(resultado.Erros, e => e.Mensagem.Contains("já pagou"));
        Assert.True(cenario.Cobranca.Ativo);
        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
    }

    [Fact]
    public async Task Inativar_sem_conseguir_cancelar_o_Pix_mantem_a_cobranca_ativa()
    {
        var cenario = new Cenario(statusNoAsaas: "PENDING");
        cenario.Pix.ErroAoCancelar = new PixException("Asaas fora do ar", 500);

        var resultado = await cenario.AlterarAtivo(false);

        Assert.True(resultado.HasValidations);
        Assert.True(cenario.Cobranca.Ativo);
    }

    [Fact]
    public async Task Inativar_cobranca_paga_nao_fala_com_o_provedor_e_ela_continua_paga()
    {
        var cenario = new Cenario(statusNoAsaas: "RECEIVED");
        cenario.Cobranca.Status = StatusCobrancaCliente.Paga;

        var resultado = await cenario.AlterarAtivo(false);

        Assert.False(resultado.HasValidations);
        Assert.False(cenario.Cobranca.Ativo);
        Assert.Equal(StatusCobrancaCliente.Paga, cenario.Cobranca.Status);
        Assert.Empty(cenario.Pix.Consultas);
        Assert.Empty(cenario.Pix.Canceladas);
    }

    [Fact]
    public async Task Reativar_cobranca_traz_de_volta_e_nao_mexe_no_Pix()
    {
        var cenario = new Cenario(statusNoAsaas: "PENDING");
        cenario.Cobranca.Ativo = false;

        var resultado = await cenario.AlterarAtivo(true);

        Assert.False(resultado.HasValidations);
        Assert.True(cenario.Cobranca.Ativo);
        Assert.Empty(cenario.Pix.Canceladas);
    }

    [Fact]
    public void Variaveis_da_recorrencia_usam_o_valor_e_o_vencimento_da_cobranca_e_nao_os_do_cadastro()
    {
        var contato = new Contato { NomeContato = "Maria", ValorFatura = 999m, DiaVencimento = 5 };
        var cobranca = new CobrancaCliente { Valor = 405m, ValorCobrado = 413.78m, DataVencimento = new DateTime(2026, 10, 20) };
        string Valor(string origem) => ResolvedorDeVariaveis.ResolverDaCobranca(new AgendamentoVariavelDto { Origem = origem }, contato, cobranca,
            new Dictionary<Guid, Parametro>(), new DateTime(2026, 11, 4));

        Assert.Equal("Maria", Valor(ResolvedorDeVariaveis.Nome));
        Assert.Equal("R$ 405,00", Valor(ResolvedorDeVariaveis.ValorFatura));
        Assert.Equal("R$ 413,78", Valor(ResolvedorDeVariaveis.ValorAtualizado));
        Assert.Equal("20/10/2026", Valor(ResolvedorDeVariaveis.DataVencimento));
    }

    [Fact]
    public void Recorrencia_usa_a_propria_cobranca_nas_variaveis_de_mes_passado_e_de_link()
    {
        var contato = new Contato { NomeContato = "Maria", ValorFatura = 999m, DiaVencimento = 5 };
        var cobranca = new CobrancaCliente { Valor = 405m, ValorCobrado = 413.78m, DataVencimento = new DateTime(2026, 10, 20) };
        string Valor(string origem) => ResolvedorDeVariaveis.ResolverDaCobranca(new AgendamentoVariavelDto { Origem = origem }, contato, cobranca,
            new Dictionary<Guid, Parametro>(), new DateTime(2026, 11, 4));

        Assert.Equal("R$ 413,78", Valor(ResolvedorDeVariaveis.ValorAtualizadoMesAnterior));
        Assert.Equal(ResolvedorDeVariaveis.MarcadorLinkPagamento, Valor(ResolvedorDeVariaveis.LinkCobrancaMesAnterior));
        Assert.Equal(ResolvedorDeVariaveis.MarcadorLinkPagamento, Valor(ResolvedorDeVariaveis.LinkCobrancaMesAtual));
    }

    // Lembrete de debito pela tela de Disparos: o link e o da cobranca de outubro que ja existe,
    // sem abrir outra (o repositorio falso estoura em Incluir) e sem gerar Pix novo enquanto o
    // atual vale.
    [Fact]
    public async Task Link_da_cobranca_do_mes_passado_reaproveita_a_cobranca_e_o_Pix_em_aberto()
    {
        var cenario = CobrancaEmAberto(pixExpiraEm: new DateTime(2026, 11, 4, 23, 59, 59));
        var comando = cenario.Comando(ResolvedorDeVariaveis.NomeCliente, ResolvedorDeVariaveis.LinkCobrancaMesAnterior,
            ResolvedorDeVariaveis.ValorAtualizadoMesAnterior);

        var falhas = await cenario.Preparador.AplicarCobrancasEmAbertoAsync(comando, null, cenario.Agora);

        Assert.Empty(falhas);
        Assert.Empty(cenario.Pix.Criadas);
        Assert.Equal(new[] { "Maria Souza", cenario.Pix.LinkPagamento(cenario.Cobranca.Txid!), "R$ 415,13" },
            comando.ParametrosBodyDoDestinatario(0));
    }

    [Fact]
    public async Task Link_da_cobranca_com_Pix_vencido_renova_o_Pix_na_mesma_cobranca()
    {
        var cenario = CobrancaEmAberto(pixExpiraEm: new DateTime(2026, 10, 20, 23, 59, 59));
        var comando = cenario.Comando(ResolvedorDeVariaveis.LinkCobrancaMesAnterior, ResolvedorDeVariaveis.ValorAtualizadoMesAnterior);

        var falhas = await cenario.Preparador.AplicarCobrancasEmAbertoAsync(comando, null, cenario.Agora);

        Assert.Empty(falhas);
        Assert.Single(cenario.Pix.Criadas);
        Assert.Equal(1, cenario.Repositorio.PixAtualizados);
        Assert.Equal(415.13m, cenario.Pix.Criadas[0].Valor);
        Assert.Equal("R$ 415,13", comando.ParametrosBodyDoDestinatario(0)[1]);
    }

    [Fact]
    public async Task Contato_sem_cobranca_em_aberto_no_mes_pedido_fica_fora_do_envio()
    {
        var cenario = CobrancaEmAberto(pixExpiraEm: new DateTime(2026, 11, 4, 23, 59, 59));
        var comando = cenario.Comando(ResolvedorDeVariaveis.LinkCobrancaMesAtual);

        var falhas = await cenario.Preparador.AplicarCobrancasEmAbertoAsync(comando, null, cenario.Agora);

        Assert.Empty(comando.Telefones);
        Assert.Contains("novembro/2026", Assert.Single(falhas).Erro);
        Assert.Empty(cenario.Pix.Criadas);
    }

    [Fact]
    public async Task Valor_do_mes_passado_sem_cobranca_sai_do_cadastro_com_os_encargos()
    {
        var cenario = CobrancaEmAberto(pixExpiraEm: new DateTime(2026, 11, 4, 23, 59, 59));
        cenario.Cobranca.Status = StatusCobrancaCliente.Paga;
        cenario.Contato.ValorFatura = 500m;
        var comando = cenario.Comando(ResolvedorDeVariaveis.ValorAtualizadoMesAnterior);

        var falhas = await cenario.Preparador.AplicarCobrancasEmAbertoAsync(comando, null, cenario.Agora);

        Assert.Empty(falhas);
        // 500 + multa de 2% (10,00) + 1% ao mes por 15 dias de atraso desde 20/10 (2,50).
        Assert.Equal(new[] { "R$ 512,50" }, comando.ParametrosBodyDoDestinatario(0));
    }

    // Botao "Pagar" da tela de Disparos pela ultima cobranca em aberto: o sufixo e o Txid dela,
    // de qualquer mes, sem abrir outra.
    [Fact]
    public async Task Botao_da_ultima_cobranca_em_aberto_leva_o_txid_da_cobranca_existente()
    {
        var cenario = CobrancaEmAberto(pixExpiraEm: new DateTime(2026, 11, 4, 23, 59, 59));
        cenario.Cobranca.DataVencimento = new DateTime(2026, 6, 20);
        var comando = cenario.Comando(ResolvedorDeVariaveis.NomeCliente);
        comando.ParametrosButton = new List<string> { ResolvedorDeVariaveis.MarcadorBotaoUltimaCobrancaEmAberto };

        var falhas = await cenario.Preparador.AplicarCobrancasEmAbertoAsync(comando, null, cenario.Agora);

        Assert.Empty(falhas);
        Assert.Empty(cenario.Pix.Criadas);
        Assert.Equal(new[] { cenario.Cobranca.Txid }, comando.ParametrosButtonDoDestinatario(0));
        Assert.Equal(new[] { "Maria Souza" }, comando.ParametrosBodyDoDestinatario(0));
    }

    [Fact]
    public async Task Botao_da_ultima_cobranca_tira_do_envio_quem_nao_tem_cobranca_em_aberto()
    {
        var cenario = CobrancaEmAberto(pixExpiraEm: new DateTime(2026, 11, 4, 23, 59, 59));
        cenario.Cobranca.Status = StatusCobrancaCliente.Paga;
        var comando = cenario.Comando();
        comando.ParametrosButton = new List<string> { ResolvedorDeVariaveis.MarcadorBotaoUltimaCobrancaEmAberto };

        var falhas = await cenario.Preparador.AplicarCobrancasEmAbertoAsync(comando, null, cenario.Agora);

        Assert.Empty(comando.Telefones);
        Assert.Contains("não tem cobrança em aberto", Assert.Single(falhas).Erro);
    }

    private record CenarioCobrancaEmAberto(PreparadorCobrancaPix Preparador, PixFalso Pix, CobrancaRepositorioFalso Repositorio,
                                           CobrancaCliente Cobranca, Contato Contato, DateTime Agora)
    {
        public EnviarMensagemTemplateMetaLoteCommand Comando(params string[] origens)
        {
            var comando = new EnviarMensagemTemplateMetaLoteCommand
            {
                IdEmpresa = Contato.EmpresaId,
                Telefones = new List<string> { Contato.Telefone },
                ContatosIds = new List<string> { Contato.Id.ToString() }
            };
            ResolvedorDeVariaveis.Preencher(comando, origens.Select(o => new AgendamentoVariavelDto { Origem = o }).ToList(),
                new[] { (Contato.Telefone, Contato) }, new Dictionary<Guid, Parametro>(), Agora);
            return comando;
        }
    }

    // Cobranca de outubro (vence 20/10) em aberto; o envio e em 04/11, 15 dias depois.
    private static CenarioCobrancaEmAberto CobrancaEmAberto(DateTime pixExpiraEm)
    {
        var empresaId = Guid.NewGuid();
        var contato = new Contato
        {
            Id = Guid.NewGuid(), EmpresaId = empresaId, Telefone = "5511999990000", NomeCliente = "Maria Souza",
            DiaVencimento = 20, ValorFatura = 405m, TaxaJuros = 2m, TaxaJurosMensal = 1m
        };
        var cobranca = new CobrancaCliente
        {
            EmpresaId = empresaId, ContatoId = contato.Id, Valor = 405m, ValorCobrado = 415.13m, DataVencimento = new DateTime(2026, 10, 20),
            Status = StatusCobrancaCliente.Vencida, PixIdExterno = "pay_antigo", PixCopiaECola = "000201antigo", PixExpiraEm = pixExpiraEm,
            Provedor = ProvedorCobranca.Asaas, RecebidaNaPlataforma = true
        };
        cobranca.Txid = CobrancaCliente.TxidDe(cobranca.Id);

        var pix = new PixFalso("PENDING");
        var repositorio = new CobrancaRepositorioFalso(cobranca);
        var dados = new DadosBancariosEmpresa { EmpresaId = empresaId, CobrancaPixAtiva = true, RecebimentoNaPlataforma = true };
        var uow = new UnitOfWorkFalso(repositorio, new DadosBancariosFalso(dados),
            new EmpresaFalsa(new Empresa { Id = empresaId, Nome = "Sebrecon", Cnpj = "19.183.412/0001-32" }), new ContatoFalso(contato));
        var preparador = new PreparadorCobrancaPix(uow, pix, new ProvedoresFalsos(pix), new CriptografiaFalsa(), NullLogger<PreparadorCobrancaPix>.Instance);

        return new CenarioCobrancaEmAberto(preparador, pix, repositorio, cobranca, contato, new DateTime(2026, 11, 4, 12, 0, 0));
    }

    private static async Task<(PixFalso, CobrancaRepositorioFalso, CobrancaCliente, CobrancaPreparada)> GarantirPix(
        string statusNoProvedor, DateTime pixExpiraEm, PixException? erroAoCancelar = null, bool pixAtivo = true)
    {
        var empresaId = Guid.NewGuid();
        var contato = new Contato
        {
            Id = Guid.NewGuid(), EmpresaId = empresaId, Telefone = "5511999990000", NomeCliente = "Maria Souza",
            DiaVencimento = 20, ValorFatura = 405m, TaxaJuros = 2m, TaxaJurosMensal = 1m
        };
        var cobranca = new CobrancaCliente
        {
            EmpresaId = empresaId, ContatoId = contato.Id, Valor = 405m, ValorCobrado = 405m, DataVencimento = new DateTime(2026, 10, 20),
            PixIdExterno = "pay_antigo", PixCopiaECola = "000201antigo", PixExpiraEm = pixExpiraEm,
            Provedor = ProvedorCobranca.Asaas, RecebidaNaPlataforma = true
        };
        cobranca.Txid = CobrancaCliente.TxidDe(cobranca.Id);

        var pix = new PixFalso(statusNoProvedor) { ErroAoCancelar = erroAoCancelar };
        var repositorio = new CobrancaRepositorioFalso(cobranca);
        var dados = new DadosBancariosEmpresa { EmpresaId = empresaId, CobrancaPixAtiva = pixAtivo, RecebimentoNaPlataforma = true };
        var uow = new UnitOfWorkFalso(repositorio, new DadosBancariosFalso(dados),
            new EmpresaFalsa(new Empresa { Id = empresaId, Nome = "Sebrecon", Cnpj = "19.183.412/0001-32" }));

        var preparada = await new PreparadorCobrancaPix(uow, pix, new ProvedoresFalsos(pix), new CriptografiaFalsa(), NullLogger<PreparadorCobrancaPix>.Instance)
            .GarantirPixAsync(cobranca, contato, new DateTime(2026, 10, 25, 12, 0, 0));

        return (pix, repositorio, cobranca, preparada);
    }

    private static async Task<(PixFalso, CobrancaPreparada)> PrepararPara(string? cpfCnpj, bool carteiraExterna = false,
        string cnpjEmpresa = "19.183.412/0001-32", bool semJuros = false, bool recebimentoNaPlataforma = false, bool semSubconta = false,
        IProvedorCobranca? ativo = null, string? email = null, string provedorRecebimento = ProvedorCobranca.Asaas,
        Action<DadosBancariosEmpresa>? ajustar = null, params IProvedorCobranca[] outros)
    {
        var empresaId = Guid.NewGuid();
        var contato = new Contato
        {
            Id = Guid.NewGuid(), EmpresaId = empresaId, Telefone = "5511999990000",
            NomeCliente = "Maria Souza", DiaVencimento = 20, ValorFatura = 405m, CpfCnpj = cpfCnpj, Email = email,
            TaxaJuros = semJuros ? null : 2m, TaxaJurosMensal = semJuros ? null : 1m
        };
        var dados = new DadosBancariosEmpresa
        {
            EmpresaId = empresaId, CobrancaPixAtiva = true, RecebimentoNaPlataforma = recebimentoNaPlataforma,
            ProvedorRecebimento = provedorRecebimento,
            AsaasWalletId = semSubconta ? null : "wal_sebrecon",
            AsaasContaId = carteiraExterna || semSubconta ? null : "acc_sebrecon",
            ComissaoTipo = semSubconta ? null : DadosBancariosEmpresa.ComissaoFixa, ComissaoValor = semSubconta ? null : 3.50m
        };
        ajustar?.Invoke(dados);
        var pix = new PixFalso("PENDING");
        var uow = new UnitOfWorkFalso(new CobrancaRepositorioFalso(new CobrancaCliente()), new DadosBancariosFalso(dados),
            new EmpresaFalsa(new Empresa { Id = empresaId, Nome = "Sebrecon", Cnpj = cnpjEmpresa }));

        var preparadas = await new PreparadorCobrancaPix(uow, pix, new ProvedoresFalsos(ativo ?? pix, outros.Append(pix).ToArray()),
                new CriptografiaFalsa(), NullLogger<PreparadorCobrancaPix>.Instance)
            .PrepararAsync(empresaId, new Template { Id = Guid.NewGuid() }, new[] { contato }, new DateTime(2026, 10, 14, 10, 0, 0));

        return (pix, preparadas[contato.Id]);
    }

    // Sebrecon saindo da conta Asaas propria para uma subconta aberta pela plataforma.
    [Fact]
    public async Task Admin_da_plataforma_abre_subconta_no_lugar_da_carteira_externa()
    {
        var (handler, pix, dados, repositorio) = CenarioSubconta(carteiraExterna: true);

        var r = await handler.Handle(ComandoSubconta(dados.EmpresaId, substituir: true, adminPlataforma: true));

        Assert.False(r.HasValidations, string.Join(" | ", r.Erros));
        Assert.Single(pix.SubcontasCriadas);
        Assert.Equal(1, repositorio.Salvamentos);
        Assert.Equal("acc_nova", dados.AsaasContaId);
        Assert.Equal("00000000-0000-0000-0000-00000000c0de", dados.AsaasWalletId);
        Assert.Equal("cripto:$aact_subconta", dados.AsaasApiKeyCriptografada);
        Assert.False(dados.CarteiraExterna);
    }

    [Theory]
    [InlineData(true, false, true)]   // carteira externa sem marcar a substituicao
    [InlineData(true, true, false)]   // admin da empresa tentando trocar a conta que recebe
    [InlineData(false, true, true)]   // subconta da plataforma: troca so pelo suporte
    public async Task Subconta_nao_substitui_conta_de_repasse_sem_as_condicoes(bool carteiraExterna, bool substituir, bool adminPlataforma)
    {
        var (handler, pix, dados, repositorio) = CenarioSubconta(carteiraExterna);
        var walletAntes = dados.AsaasWalletId;

        var r = await handler.Handle(ComandoSubconta(dados.EmpresaId, substituir, adminPlataforma));

        Assert.True(r.HasValidations);
        Assert.Empty(pix.SubcontasCriadas);
        Assert.Equal(0, repositorio.Salvamentos);
        Assert.Equal(walletAntes, dados.AsaasWalletId);
    }

    private static (CriaSubcontaAsaasHandler, PixFalso, DadosBancariosEmpresa, DadosBancariosFalso) CenarioSubconta(bool carteiraExterna)
    {
        var empresaId = Guid.NewGuid();
        var dados = new DadosBancariosEmpresa
        {
            EmpresaId = empresaId,
            ProvedorRecebimento = ProvedorCobranca.Asaas,
            AsaasWalletId = "wal_sebrecon",
            AsaasContaId = carteiraExterna ? null : "acc_sebrecon"
        };
        var repositorio = new DadosBancariosFalso(dados);
        var pix = new PixFalso("PENDING");
        var uow = new UnitOfWorkFalso(new CobrancaRepositorioFalso(new CobrancaCliente()), repositorio,
            new EmpresaFalsa(new Empresa { Id = empresaId, Nome = "Sebrecon", Cnpj = "19.183.412/0001-32" }));
        var handler = new CriaSubcontaAsaasHandler(uow, pix, new CriptografiaFalsa(), NullLogger<CriaSubcontaAsaasHandler>.Instance);
        return (handler, pix, dados, repositorio);
    }

    private static CriaSubcontaAsaasCommand ComandoSubconta(Guid empresaId, bool substituir, bool adminPlataforma) => new()
    {
        EmpresaId = empresaId,
        Nome = "Sebrecon Contabilidade Ltda",
        Email = "financeiro@sebrecon.com.br",
        CpfCnpj = "19.183.412/0001-32",
        TipoEmpresa = "LIMITED",
        Celular = "(11) 99999-8888",
        FaturamentoMensal = 50000m,
        Endereco = "Rua Teste",
        Numero = "100",
        Bairro = "Centro",
        Cep = "01001-000",
        SubstituirCarteiraExterna = substituir,
        SolicitanteEhAdminDaPlataforma = adminPlataforma
    };

    // Criptografia reversivel e visivel: o teste confere qual token chegou ao provedor.
    private class CriptografiaFalsa : ICriptografiaService
    {
        public bool Configurada => true;
        public string Criptografar(string textoPuro) => "cripto:" + textoPuro;
        public string Descriptografar(string textoCriptografado) => textoCriptografado.Replace("cripto:", "");
    }

    private static void ContaMercadoPagoConectada(DadosBancariosEmpresa dados)
    {
        dados.ProvedorRecebimento = ProvedorCobranca.MercadoPago;
        dados.MercadoPagoUserId = "123456";
        dados.MercadoPagoAccessTokenCriptografado = "cripto:APP_USR-da-empresa";
        dados.MercadoPagoRefreshTokenCriptografado = "cripto:TG-refresh";
        dados.MercadoPagoTokenExpiraEm = DateTime.Now.AddDays(100);
        dados.ComissaoTipo = DadosBancariosEmpresa.ComissaoPercentual;
        dados.ComissaoValor = 10m;
    }

    private class EmpresaFalsa : IEmpresaRepository
    {
        private readonly Empresa _empresa;
        public EmpresaFalsa(Empresa empresa) => _empresa = empresa;
        public Task<Empresa?> ObterPorId(Guid id) => Task.FromResult<Empresa?>(id == _empresa.Id ? _empresa : null);
        public Task<Guid> Incluir(Empresa empresa) => throw new NotSupportedException();
        public Task<Guid> Alterar(Empresa empresa) => throw new NotSupportedException();
        public Task<int> Excluir(string id) => throw new NotSupportedException();
        public Task<string?> ObterMetaAccessToken(Guid id) => throw new NotSupportedException();
        public Task<string?> ObterWabaId(Guid id) => throw new NotSupportedException();
        public Task<string?> ObterPhoneNumberId(Guid id) => throw new NotSupportedException();
        public Task<string?> ObterAppIdMeta(Guid id) => throw new NotSupportedException();
        public Task<List<Guid>> ObterTodasPorPhoneNumberId(string phoneNumberId) => throw new NotSupportedException();
        public Task AtualizarWabaId(Guid id, string wabaId) => throw new NotSupportedException();
        public Task AtualizarCredenciaisMeta(Guid id, string? wabaId, string? phoneNumberId, string? metaAccessToken) => throw new NotSupportedException();
        public Task<List<Empresa>> Obter() => throw new NotSupportedException();
    }

    private class DadosBancariosFalso : IDadosBancariosEmpresaRepository
    {
        private readonly DadosBancariosEmpresa _dados;
        public DadosBancariosFalso(DadosBancariosEmpresa dados) => _dados = dados;
        public Task<DadosBancariosEmpresa?> ObterPorEmpresa(Guid empresaId) => Task.FromResult<DadosBancariosEmpresa?>(_dados);
        public int Salvamentos { get; private set; }
        public Task Salvar(DadosBancariosEmpresa dados)
        {
            Salvamentos++;
            return Task.CompletedTask;
        }
        public Task<IEnumerable<DadosBancariosEmpresa>> ObterComMercadoPagoVencendo(DateTime ate) => throw new NotSupportedException();
    }

    private class Cenario
    {
        public CobrancaCliente Cobranca { get; }
        public PixFalso Pix { get; }
        public NotificadorFalso Notificador { get; } = new();
        public BaixaCobrancaPix Baixa { get; }

        public Contato Contato { get; }
        public CobrancaRepositorioFalso Repositorio { get; }

        // dadosDaEmpresa informado = cobranca feita na conta Mercado Pago da empresa (nao na plataforma).
        // empresaComPix = a empresa ainda tem cobranca Pix ativa, recebida na plataforma: o Pix
        // vencido pode ser renovado. Sem isso a empresa aparece com o Pix desligado.
        public Cenario(string statusNoAsaas, IProvedorCobranca? ativo = null, string? provedorDaCobranca = null,
                       DadosBancariosEmpresa? dadosDaEmpresa = null, bool empresaComPix = false)
        {
            var empresaId = dadosDaEmpresa?.EmpresaId ?? Guid.NewGuid();
            Contato = new Contato
            {
                Id = Guid.NewGuid(), EmpresaId = empresaId, Telefone = "5511999990000", NomeCliente = "Maria Souza",
                DiaVencimento = 20, ValorFatura = 405m, TaxaJuros = 2m, TaxaJurosMensal = 1m
            };
            Cobranca = new CobrancaCliente
            {
                EmpresaId = empresaId,
                ContatoId = Contato.Id,
                Valor = 405m,
                ValorCobrado = 405m,
                DataVencimento = HorarioBrasilia.Agora().Date,
                PixIdExterno = "pay_123",
                PixExpiraEm = HorarioBrasilia.Agora().AddHours(5),
                Provedor = provedorDaCobranca,
                RecebidaNaPlataforma = provedorDaCobranca == ProvedorCobranca.MercadoPago && dadosDaEmpresa == null
            };
            Cobranca.Txid = CobrancaCliente.TxidDe(Cobranca.Id);

            var dados = dadosDaEmpresa ?? new DadosBancariosEmpresa
            {
                EmpresaId = empresaId, CobrancaPixAtiva = empresaComPix, RecebimentoNaPlataforma = true
            };

            Pix = new PixFalso(statusNoAsaas);
            Repositorio = new CobrancaRepositorioFalso(Cobranca);
            _unitOfWork = new UnitOfWorkFalso(Repositorio, new DadosBancariosFalso(dados),
                new EmpresaFalsa(new Empresa { Id = empresaId, Nome = "Sebrecon", Cnpj = "19.183.412/0001-32" }),
                new ContatoFalso(Contato));
            var provedores = new ProvedoresFalsos(ativo ?? Pix, Pix);
            var preparador = new PreparadorCobrancaPix(_unitOfWork, Pix, provedores, new CriptografiaFalsa(), NullLogger<PreparadorCobrancaPix>.Instance);
            Baixa = new BaixaCobrancaPix(_unitOfWork, provedores, new CriptografiaFalsa(), Notificador, preparador, NullLogger<BaixaCobrancaPix>.Instance);
        }

        private readonly UnitOfWorkFalso _unitOfWork;

        public Task<Response<SimulaPagamentoSandboxResult>> SimularPagamento() =>
            new SimulaPagamentoSandboxHandler(_unitOfWork, Pix, Baixa, NullLogger<SimulaPagamentoSandboxHandler>.Instance)
                .Handle(new SimulaPagamentoSandboxCommand { CobrancaClienteId = Cobranca.Id });

        public Task<Response<AlteraAtivoCobrancaClienteResult>> AlterarAtivo(bool ativo) =>
            new AlteraAtivoCobrancaClienteHandler(_unitOfWork,
                    new PreparadorCobrancaPix(_unitOfWork, Pix, new ProvedoresFalsos(Pix), new CriptografiaFalsa(), NullLogger<PreparadorCobrancaPix>.Instance),
                    NullLogger<AlteraAtivoCobrancaClienteHandler>.Instance)
                .Handle(new AlteraAtivoCobrancaClienteCommand { CobrancaClienteId = Cobranca.Id, Ativo = ativo });
    }

    private class PixFalso : IPixService, IProvedorCobranca
    {
        private string _status;
        public List<string> Consultas { get; } = new();
        public List<string> Canceladas { get; } = new();

        public PixFalso(string status) => _status = status;

        public string Nome => ProvedorCobranca.Asaas;
        public bool ExigeCpfCnpjDoPagador => true;

        Task<ConsultaCobrancaPix> IProvedorCobranca.ConsultarCobrancaAsync(string idExterno, string? tokenConta) => ConsultarCobrancaAsync(idExterno);
        Task IProvedorCobranca.CancelarCobrancaAsync(string idExterno, string? tokenConta) => CancelarCobrancaAsync(idExterno);

        public Task<ConsultaCobrancaPix> ConsultarCobrancaAsync(string idExterno)
        {
            Consultas.Add(idExterno);
            return Task.FromResult(new ConsultaCobrancaPix(_status, _status == "RECEIVED" ? 405m : null, DateTime.Now, null));
        }

        public PixException? ErroAoCancelar { get; set; }

        public Task CancelarCobrancaAsync(string idExterno)
        {
            if (ErroAoCancelar != null) throw ErroAoCancelar;
            Canceladas.Add(idExterno);
            return Task.CompletedTask;
        }

        public List<NovaCobrancaPix> Criadas { get; } = new();
        public int ConsultasDeSubconta { get; private set; }

        public Task<PixGerado> CriarCobrancaAsync(NovaCobrancaPix cobranca)
        {
            Criadas.Add(cobranca);
            return Task.FromResult(new PixGerado("pay_novo", "000201...", "PENDING"));
        }

        public Task<SubcontaExistente?> ObterSubcontaAsync(string walletId) => throw new NotSupportedException();

        public Task<PagadorPix> PagadorPadraoDaSubcontaAsync(string walletId)
        {
            ConsultasDeSubconta++;
            return Task.FromResult(new PagadorPix("Clientes Sebrecon", "19183412000132", null));
        }

        public List<NovaSubconta> SubcontasCriadas { get; } = new();

        public Task<SubcontaCriada> CriarSubcontaAsync(NovaSubconta subconta)
        {
            SubcontasCriadas.Add(subconta);
            return Task.FromResult(new SubcontaCriada("acc_nova", "00000000-0000-0000-0000-00000000c0de", "$aact_subconta"));
        }
        public Task<SituacaoSubconta> ConsultarSituacaoSubcontaAsync(string apiKeySubconta) => throw new NotSupportedException();
        public Task TestarCredenciaisAsync() => Task.CompletedTask;

        public bool Sandbox { get; set; } = true;
        public List<string> PagamentosSimulados { get; } = new();

        // Como no sandbox real: depois do confirm o GET /payments ja devolve RECEIVED.
        public Task<string> ConfirmarPagamentoSandboxAsync(string idExterno)
        {
            PagamentosSimulados.Add(idExterno);
            _status = "RECEIVED";
            return Task.FromResult(_status);
        }
        public string LinkPagamento(string txid) => $"https://teste/pix/{txid}";
        public string UrlQrCode(string txid) => $"https://teste/pix/{txid}/qrcode.png";
    }

    private class ProvedoresFalsos : IProvedoresCobranca
    {
        private readonly IProvedorCobranca[] _todos;

        public ProvedoresFalsos(IProvedorCobranca ativo, params IProvedorCobranca[] outros)
        {
            Ativo = ativo;
            _todos = outros.Prepend(ativo).ToArray();
        }

        public IProvedorCobranca Ativo { get; }

        public IProvedorCobranca Do(string? nome) =>
            _todos.First(p => p.Nome == (nome ?? ProvedorCobranca.Asaas));
    }

    // Status da order: "processed" = paga (accredited), "action_required" = aguardando o Pix.
    private class MercadoPagoFalso : IProvedorCobranca
    {
        private readonly string _status;
        public List<NovaCobrancaPix> Criadas { get; } = new();
        public List<string> Consultas { get; } = new();
        public List<string> Canceladas { get; } = new();

        public MercadoPagoFalso(string status) => _status = status;

        public string Nome => ProvedorCobranca.MercadoPago;
        public bool ExigeCpfCnpjDoPagador => false;

        // Token usado em cada consulta/cancelamento (nulo = conta da plataforma).
        public List<string?> TokensUsados { get; } = new();

        public Task<PixGerado> CriarCobrancaAsync(NovaCobrancaPix cobranca)
        {
            Criadas.Add(cobranca);
            return Task.FromResult(new PixGerado("ORD_NOVA", "000201...mp", "action_required", "https://www.mercadopago.com.br/payments/1/ticket"));
        }

        public Task<ConsultaCobrancaPix> ConsultarCobrancaAsync(string idExterno, string? tokenConta)
        {
            Consultas.Add(idExterno);
            TokensUsados.Add(tokenConta);
            var paga = _status == "processed";
            return Task.FromResult(new ConsultaCobrancaPix(_status, paga ? 405m : null, paga ? DateTime.Now : null, null,
                PagaNoProvedor: paga, AguardandoPagamento: _status == "action_required"));
        }

        public Task CancelarCobrancaAsync(string idExterno, string? tokenConta)
        {
            Canceladas.Add(idExterno);
            TokensUsados.Add(tokenConta);
            return Task.CompletedTask;
        }

        public Task TestarCredenciaisAsync() => Task.CompletedTask;
    }

    private class NotificadorFalso : INotificadorCobranca
    {
        public List<(Guid, Guid, string)> Avisos { get; } = new();

        public Task NotificarCobrancaAtualizadaAsync(Guid empresaId, Guid cobrancaId, string status)
        {
            Avisos.Add((empresaId, cobrancaId, status));
            return Task.CompletedTask;
        }
    }

    private class CobrancaRepositorioFalso : ICobrancaClienteRepository
    {
        private readonly CobrancaCliente _cobranca;

        public CobrancaRepositorioFalso(CobrancaCliente cobranca) => _cobranca = cobranca;

        public Task<CobrancaCliente?> ObterPorTxid(string txid) =>
            Task.FromResult(txid == _cobranca.Txid ? _cobranca : null);

        public Task<IEnumerable<CobrancaCliente>> ObterPendentesComPix(DateTime expiradoDesde) =>
            Task.FromResult<IEnumerable<CobrancaCliente>>(new[] { _cobranca });

        public Task<int> BaixarPix(Guid id, DateTime dataPagamento, decimal valorPago, string? endToEndId)
        {
            if (id != _cobranca.Id || !StatusCobrancaCliente.EmAberto(_cobranca.Status)) return Task.FromResult(0);
            _cobranca.Status = StatusCobrancaCliente.Paga;
            _cobranca.DataPagamento = dataPagamento;
            _cobranca.ValorPago = valorPago;
            return Task.FromResult(1);
        }

        public int PixAtualizados { get; private set; }

        public Task<int> AtualizarPix(CobrancaCliente cobranca)
        {
            PixAtualizados++;
            return Task.FromResult(1);
        }

        public Task Incluir(CobrancaCliente cobranca) => throw new NotSupportedException();
        public Task<CobrancaCliente?> ObterPorId(Guid id, Guid? empresaIdSolicitante) => Task.FromResult<CobrancaCliente?>(id == _cobranca.Id ? _cobranca : null);
        public Task<IEnumerable<CobrancaCliente>> ObterPorEmpresa(Guid? empresaIdSolicitante, string? status, DateTime? dataInicio = null, DateTime? dataFim = null, bool apenasInativas = false) => throw new NotSupportedException();
        public Task<int> MarcarPaga(Guid id, Guid? empresaIdSolicitante, DateTime dataPagamento) => throw new NotSupportedException();
        public Task<int> MarcarVencida(Guid id) => throw new NotSupportedException();
        public Task<IEnumerable<CobrancaCliente>> ObterEmAtraso(Guid? empresaIdSolicitante, DateTime hoje) => throw new NotSupportedException();

        public Task<IEnumerable<CobrancaCliente>> ObterEmAbertoDosContatos(Guid empresaId, IEnumerable<Guid> contatoIds, DateTime? vencimentoDe, DateTime? vencimentoAte) =>
            Task.FromResult<IEnumerable<CobrancaCliente>>(
                contatoIds.Contains(_cobranca.ContatoId) && _cobranca.Ativo && StatusCobrancaCliente.EmAberto(_cobranca.Status)
                && (vencimentoDe == null || _cobranca.DataVencimento >= vencimentoDe)
                && (vencimentoAte == null || _cobranca.DataVencimento < vencimentoAte)
                    ? new[] { _cobranca }
                    : Array.Empty<CobrancaCliente>());

        public Task<int> Inativar(Guid id, Guid? empresaIdSolicitante, DateTime agora)
        {
            _cobranca.Ativo = false;
            _cobranca.PixExpiraEm = agora;
            return Task.FromResult(1);
        }

        public Task<int> Reativar(Guid id, Guid? empresaIdSolicitante)
        {
            _cobranca.Ativo = true;
            return Task.FromResult(1);
        }
    }

    private class ContatoFalso : IContatoRepository
    {
        private readonly Contato _contato;
        public ContatoFalso(Contato contato) => _contato = contato;

        public Task<IEnumerable<Contato>> ObterPorIds(Guid empresaId, IEnumerable<Guid> ids) =>
            Task.FromResult(ids.Contains(_contato.Id) ? new[] { _contato } : Enumerable.Empty<Contato>());

        public Task Incluir(Contato contato) => throw new NotSupportedException();
        public Task<int> Alterar(Contato contato, Guid? empresaIdSolicitante) => throw new NotSupportedException();
        public Task<ResultadoExclusaoContato> Excluir(string id, Guid? empresaIdSolicitante) => throw new NotSupportedException();
        public Task<int> Reativar(Guid id, Guid? empresaIdSolicitante) => throw new NotSupportedException();
        public Task<Contato?> ObterPorTelefone(Guid empresaId, string telefone) => throw new NotSupportedException();
        public Task<IEnumerable<Guid>> ObterEmpresasComTelefone(IEnumerable<Guid> empresas, IEnumerable<string> telefones) => throw new NotSupportedException();
        public Task<Contato?> ObterPorId(Guid id, Guid? empresaIdSolicitante) => throw new NotSupportedException();
        public Task<IEnumerable<Contato>> ObterPorEmpresa(Guid? empresaId, bool apenasInativos = false) => throw new NotSupportedException();
        public Task<int> PreencherNomeSeVazio(Guid id, string nome) => throw new NotSupportedException();
    }

    private class UnitOfWorkFalso : IUnitOfWork
    {
        private readonly IDadosBancariosEmpresaRepository? _dadosBancarios;
        private readonly IEmpresaRepository? _empresa;
        private readonly IContatoRepository? _contato;

        public UnitOfWorkFalso(ICobrancaClienteRepository cobrancas, IDadosBancariosEmpresaRepository? dadosBancarios = null,
                               IEmpresaRepository? empresa = null, IContatoRepository? contato = null)
        {
            CobrancaCliente = cobrancas;
            _dadosBancarios = dadosBancarios;
            _empresa = empresa;
            _contato = contato;
        }

        public ICobrancaClienteRepository CobrancaCliente { get; }

        public ICompaniesRepository CompaniesRepository => throw new NotSupportedException();
        public IFlowsRepository FlowsRepository => throw new NotSupportedException();
        public IFlowRepository Flow => throw new NotSupportedException();
        public IConversationsRepository ConversationsRepository => throw new NotSupportedException();
        public IEmpresaRepository Empresa => _empresa ?? throw new NotSupportedException();
        public IUsuarioRepository Usuario => throw new NotSupportedException();
        public IContatoRepository Contato => _contato ?? throw new NotSupportedException();
        public IPerfilRepository Perfil => throw new NotSupportedException();
        public IParametroRepository Parametro => throw new NotSupportedException();
        public INumeroRepository Numero => throw new NotSupportedException();
        public ITemplateRepository Template => throw new NotSupportedException();
        public IHistoricoDisparoRepository HistoricoDisparo => throw new NotSupportedException();
        public IConversationStateRepository ConversationState => throw new NotSupportedException();
        public ITagRepository Tag => throw new NotSupportedException();
        public ICampanhaRepository Campanha => throw new NotSupportedException();
        public IWebhookConfigRepository WebhookConfig => throw new NotSupportedException();
        public IProdutoRepository Produto => throw new NotSupportedException();
        public IPipelineRepository Pipeline => throw new NotSupportedException();
        public IMensagemRecebidaRepository MensagemRecebida => throw new NotSupportedException();
        public IRelatorioRepository Relatorio => throw new NotSupportedException();
        public IAssinaturaRepository Assinatura => throw new NotSupportedException();
        public IOrigemLeadRepository OrigemLead => throw new NotSupportedException();
        public IAgendamentoRepository Agendamento => throw new NotSupportedException();
        public IDadosBancariosEmpresaRepository DadosBancariosEmpresa => _dadosBancarios ?? throw new NotSupportedException();
        public IDisparoLoteRepository DisparoLote => throw new NotSupportedException();
        public void Commit() { }
        public void BeginTransaction() { }
        public void Rollback() { }
        public void Dispose() { }
    }
}
