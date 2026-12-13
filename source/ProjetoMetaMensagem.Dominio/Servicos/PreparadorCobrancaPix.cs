using Microsoft.Extensions.Logging;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Helpers;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos.Meta;
using ProjetoMetaMensagem.Dominio.UseCases.Messages.EnviarMensagemTemplateMetaLote;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.Servicos
{
    // A cobranca precisa existir ANTES do envio: o Pix (copia e cola, link da pagina, QR) vai
    // dentro da mensagem. A CobrancaCliente so e gravada depois que a Meta aceita o envio
    // (precisa do HistoricoDisparoId); ate la ela vive aqui, em memoria.
    public class CobrancaPreparada
    {
        public CobrancaCliente Cobranca { get; set; } = null!;

        // Preenchido quando a empresa tem cobranca Pix ativa mas o Pix deste contato nao saiu
        // (Asaas fora, comissao maior que a fatura, contato sem valor). O destinatario nao
        // deve receber uma cobranca sem forma de pagamento.
        public string? Erro { get; set; }

        // Provedor fora ou sem conexao, nao um dado errado: a fila tenta de novo.
        public bool ErroTransitorio { get; set; }

        public bool TemPix => Cobranca.Txid != null;
        public string? LinkPagamento { get; set; }
        public string? UrlQrCode { get; set; }
    }

    // Onde o Pix entra no template alem das variaveis do corpo: botao de URL com parte variavel
    // (pagina do Pix, sufixo = txid) e cabecalho de imagem (QR code). So preenche o que quem
    // disparou deixou em branco -- um cabecalho de logo informado na tela continua valendo.
    public static class PixNoTemplate
    {
        public static bool TemBotaoUrlDinamico(Template template) =>
            template.Componentes.Any(c => c.Tipo == Enums.TipoComponenteTemplate.Buttons
                && (c.Botoes ?? new()).Any(b => b.Tipo == Enums.TipoBotaoTemplate.Url && (b.Url ?? string.Empty).Contains("{{")));

        public static bool TemCabecalhoImagem(Template template) =>
            template.Componentes.Any(c => c.Tipo == Enums.TipoComponenteTemplate.Header && c.FormatMidia == Enums.TipoMidiaTemplate.Image);

        // Template de cobranca com botao de pagamento e sem Pix gerado: a Meta recusaria o envio
        // por falta do parametro do botao, com uma mensagem que ninguem entende. Barra antes.
        public static string? ErroDoBotaoSemPix(Template? template, CobrancaPreparada? preparada, bool botaoInformado)
        {
            if (template == null || !template.GeraCobranca || botaoInformado) return null;
            if (!TemBotaoUrlDinamico(template) || (preparada != null && preparada.TemPix)) return null;

            return "O template tem botão de pagamento Pix, mas a empresa não tem cobrança Pix ativa nos dados bancários.";
        }
    }

    public interface IPreparadorCobrancaPix
    {
        Task<Dictionary<Guid, CobrancaPreparada>> PrepararAsync(Guid empresaId, Template template, IEnumerable<Contato> contatos, DateTime agora);

        // Pix pagavel de uma cobranca ja gravada: reaproveita o atual se ainda vale; senao encerra
        // o anterior e grava um novo, com os encargos do dia, na mesma cobranca e no mesmo link.
        // Problema volta em Erro.
        Task<CobrancaPreparada> GarantirPixAsync(CobrancaCliente cobranca, Contato contato, DateTime agora);

        // Tira do ar o Pix de uma cobranca que vai sair de cena. Devolve o motivo quando nao pode
        // seguir: o cliente ja pagou (a baixa e feita aqui) ou o provedor nao confirmou o cancelamento.
        Task<string?> EncerrarPixAsync(CobrancaCliente cobranca);

        // Cancela no Asaas o Pix das cobrancas que nao foram enviadas. Nunca lanca excecao.
        Task DescartarAsync(Guid empresaId, IEnumerable<CobrancaPreparada> naoEnviadas);

        // Troca os marcadores de Pix (ver ResolvedorDeVariaveis) pelos valores desta cobranca.
        // Devolve erro quando o template pede Pix e a cobranca nao tem.
        string? AplicarNasVariaveis(List<string> valores, CobrancaPreparada? preparada);

        // Troca os marcadores de Pix nas variaveis de cada destinatario, preenche botao/QR por
        // contato e tira da lista quem nao pode receber (Pix nao gerado). Devolve as falhas
        // desses destinatarios, no formato do resultado da Meta.
        List<ResultadoEnvioTemplate> AplicarNoLote(EnviarMensagemTemplateMetaLoteCommand command, Template? template, Dictionary<Guid, CobrancaPreparada>? preparadas);

        // Troca os marcadores de cobranca em aberto (link do mes atual/passado e valor do mes
        // passado, botao da ultima em aberto) pelos da cobranca que cada contato ja tem, sem abrir
        // outra. Tira da lista quem nao tem a cobranca pedida e devolve essas falhas. Roda antes do AplicarNoLote.
        Task<List<ResultadoEnvioTemplate>> AplicarCobrancasEmAbertoAsync(EnviarMensagemTemplateMetaLoteCommand command, Template? template, DateTime agora);
    }

    public class PreparadorCobrancaPix : IPreparadorCobrancaPix
    {
        // Lote de centenas de contatos nao pode abrir centenas de conexoes simultaneas no provedor
        // (no Asaas cada Pix sao 2 a 4 chamadas: cliente, cobranca e QR).
        private const int ChamadasSimultaneas = 5;

        private readonly IUnitOfWork _unitOfWork;
        // Asaas: cliente padrao da subconta e os links da nossa pagina do Pix (que servem a
        // qualquer provedor). Quem gera o Pix e o provedor ativo.
        private readonly IPixService _pix;
        private readonly IProvedoresCobranca _provedores;
        private readonly ICriptografiaService _criptografia;
        private readonly ILogger<PreparadorCobrancaPix> _logger;

        public PreparadorCobrancaPix(IUnitOfWork unitOfWork, IPixService pix, IProvedoresCobranca provedores,
                                     ICriptografiaService criptografia, ILogger<PreparadorCobrancaPix> logger)
        {
            _unitOfWork = unitOfWork;
            _pix = pix;
            _provedores = provedores;
            _criptografia = criptografia;
            _logger = logger;
        }

        public async Task<Dictionary<Guid, CobrancaPreparada>> PrepararAsync(Guid empresaId, Template template, IEnumerable<Contato> contatos, DateTime agora)
        {
            var preparadas = new Dictionary<Guid, CobrancaPreparada>();
            foreach (var contato in contatos)
            {
                if (preparadas.ContainsKey(contato.Id)) continue;

                // HistoricoDisparoId fica vazio ate o envio dar certo.
                var cobranca = CobrancaClienteFactory.Criar(contato, template.Id, Guid.Empty, agora);
                var calculo = CalculoCobrancaPix.Calcular(cobranca.Valor, contato.TaxaJuros, contato.TaxaJurosMensal, cobranca.DataVencimento, agora);
                cobranca.Multa = calculo.Multa;
                cobranca.Juros = calculo.Juros;
                cobranca.ValorCobrado = calculo.ValorCobrado;

                preparadas[contato.Id] = new CobrancaPreparada { Cobranca = cobranca };
            }

            var dados = await _unitOfWork.DadosBancariosEmpresa.ObterPorEmpresa(empresaId);
            if (dados == null || !dados.CobrancaPixAtiva) return preparadas;

            ContextoDaEmpresa contexto;
            try
            {
                contexto = await ObterContextoAsync(empresaId, dados, agora);
            }
            catch (PixException ex)
            {
                foreach (var preparada in preparadas.Values)
                {
                    preparada.Erro = $"Pix não gerado: {ex.Message}";
                    preparada.ErroTransitorio = EhTransitorio(ex);
                }
                return preparadas;
            }

            using var limite = new SemaphoreSlim(ChamadasSimultaneas);
            var contatoPorId = contatos.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());

            await Task.WhenAll(preparadas.Values.Select(async preparada =>
            {
                await limite.WaitAsync();
                try
                {
                    await GerarPix(contexto, preparada, contatoPorId[preparada.Cobranca.ContatoId], agora);
                }
                finally
                {
                    limite.Release();
                }
            }));

            return preparadas;
        }

        public async Task<CobrancaPreparada> GarantirPixAsync(CobrancaCliente cobranca, Contato contato, DateTime agora)
        {
            var preparada = new CobrancaPreparada { Cobranca = cobranca };

            // Mesma folga do Pix novo (GerarPix): nao reenvia um que expira em minutos.
            if (cobranca.Txid != null && cobranca.PixIdExterno != null && cobranca.PixExpiraEm >= agora.AddHours(1))
            {
                preparada.LinkPagamento = _pix.LinkPagamento(cobranca.Txid);
                preparada.UrlQrCode = _pix.UrlQrCode(cobranca.Txid);
                return preparada;
            }

            var dados = await _unitOfWork.DadosBancariosEmpresa.ObterPorEmpresa(cobranca.EmpresaId);
            if (dados == null || !dados.CobrancaPixAtiva)
            {
                preparada.Erro = "A empresa não tem cobrança Pix ativa nos dados bancários.";
                return preparada;
            }

            ContextoDaEmpresa contexto;
            try
            {
                if (!await EncerrarPixAnteriorAsync(preparada)) return preparada;
                contexto = await ObterContextoAsync(cobranca.EmpresaId, dados, agora);
            }
            catch (PixException ex)
            {
                // Sem confirmar que o anterior acabou, um Pix novo deixaria dois pagaveis ao mesmo tempo.
                preparada.Erro = $"Pix não gerado: {ex.Message}";
                return preparada;
            }

            var calculo = CalculoCobrancaPix.Calcular(cobranca.Valor, contato.TaxaJuros, contato.TaxaJurosMensal, cobranca.DataVencimento, agora);
            cobranca.Multa = calculo.Multa;
            cobranca.Juros = calculo.Juros;
            cobranca.ValorCobrado = calculo.ValorCobrado;

            await GerarPix(contexto, preparada, contato, agora);
            if (preparada.Erro != null) return preparada;

            // Gravado antes do envio: a pagina do link precisa dele, e se a Meta recusar a proxima
            // tentativa reaproveita este Pix.
            if (await _unitOfWork.CobrancaCliente.AtualizarPix(cobranca) == 0)
            {
                await DescartarAsync(cobranca.EmpresaId, new[] { preparada });
                preparada.Erro = "Esta cobrança não está mais em aberto.";
            }

            return preparada;
        }

        public async Task<string?> EncerrarPixAsync(CobrancaCliente cobranca)
        {
            try
            {
                return await EncerrarPixAnteriorAsync(new CobrancaPreparada { Cobranca = cobranca })
                    ? null
                    : "O cliente já pagou o Pix desta cobrança. A baixa foi feita agora.";
            }
            catch (PixException ex)
            {
                return $"Não foi possível cancelar o Pix: {ex.Message}";
            }
        }

        // false = o cliente ja pagou; a baixa foi feita aqui e nao ha o que cobrar.
        private async Task<bool> EncerrarPixAnteriorAsync(CobrancaPreparada preparada)
        {
            var cobranca = preparada.Cobranca;
            if (string.IsNullOrEmpty(cobranca.PixIdExterno)) return true;

            var provedor = _provedores.Do(cobranca.Provedor);
            var token = cobranca.RecebidaNaPlataforma ? null : await TokenDaContaAsync(cobranca.EmpresaId, cobranca.Provedor);

            ConsultaCobrancaPix consulta;
            try
            {
                consulta = await provedor.ConsultarCobrancaAsync(cobranca.PixIdExterno, token);
            }
            catch (PixException ex) when (ex.StatusHttp == 404)
            {
                return true;
            }

            if (consulta.Paga)
            {
                await _unitOfWork.CobrancaCliente.BaixarPix(cobranca.Id, consulta.PagoEm ?? HorarioBrasilia.Agora(), consulta.ValorPago!.Value, consulta.EndToEndId);
                preparada.Erro = "O cliente já pagou o Pix desta cobrança. A baixa foi feita agora e nada foi enviado.";
                return false;
            }

            if (consulta.Pendente)
            {
                // A consulta periodica pode ter cancelado o mesmo Pix agora ha pouco.
                try { await provedor.CancelarCobrancaAsync(cobranca.PixIdExterno, token); }
                catch (PixException ex) when (ex.StatusHttp == 404) { }
            }

            return true;
        }

        private record ContextoDaEmpresa(IProvedorCobranca Provedor, DestinoRecebimento Destino, string? TokenConta,
                                         DadosBancariosEmpresa Dados, PagadorPix? PagadorExterno, string? NomeEmpresa);

        private async Task<ContextoDaEmpresa> ObterContextoAsync(Guid empresaId, DadosBancariosEmpresa dados, DateTime agora)
        {
            var destino = DestinoRecebimento.Resolver(dados, agora);
            var provedor = destino.NaPlataforma ? _provedores.Ativo : _provedores.Do(destino.Provedor);
            var tokenConta = destino.Tipo == TipoDestinoRecebimento.ContaMercadoPagoEmpresa
                ? _criptografia.Descriptografar(dados.MercadoPagoAccessTokenCriptografado!)
                : null;

            // Conta Asaas propria da empresa: o GET /accounts da plataforma nao a enxerga, entao o
            // cliente padrao sai do cadastro da empresa. Na conta da plataforma tambem: pode nem
            // existir subconta para consultar.
            var empresa = await _unitOfWork.Empresa.ObterPorId(empresaId);
            PagadorPix? pagadorExterno = null;
            if (provedor.ExigeCpfCnpjDoPagador && (dados.CarteiraExterna || destino.NaPlataforma)
                && empresa != null && DocumentoHelper.CpfCnpjValido(empresa.Cnpj))
                pagadorExterno = new PagadorPix($"Clientes {empresa.Nome}", DocumentoHelper.SoDigitos(empresa.Cnpj)!, null);

            var nomeEmpresa = string.IsNullOrWhiteSpace(empresa?.Nome) ? null : empresa!.Nome.Trim();
            return new ContextoDaEmpresa(provedor, destino, tokenConta, dados, pagadorExterno, nomeEmpresa);
        }

        private async Task GerarPix(ContextoDaEmpresa contexto, CobrancaPreparada preparada, Contato contato, DateTime agora)
        {
            var (provedor, destino, tokenConta, dados, pagadorExterno, nomeEmpresa) = contexto;
            var cobranca = preparada.Cobranca;
            var faltando = FaltaDadoDeCobranca(contato);
            if (faltando != null)
            {
                preparada.Erro = $"Pix não gerado: o cadastro do contato está sem {faltando}, obrigatório para gerar a cobrança Pix.";
                return;
            }

            if (cobranca.ValorCobrado is not > 0m)
            {
                preparada.Erro = "Contato sem valor de fatura cadastrado: não dá para gerar o Pix.";
                return;
            }

            // Na conta da empresa a comissao sempre existe: DestinoRecebimento so sai da plataforma
            // com ela definida.
            CalculoComissao.Resultado? divisao = null;
            if (!destino.NaPlataforma)
            {
                divisao = CalculoComissao.Calcular(cobranca.ValorCobrado.Value, dados.ComissaoTipo!, dados.ComissaoValor!.Value);
                if (divisao == null)
                {
                    preparada.Erro = "Pix não gerado: o valor da cobrança não cobre a comissão da plataforma.";
                    return;
                }
            }

            var txid = CobrancaCliente.TxidDe(cobranca.Id);
            var expiraEm = CalculoCobrancaPix.Calcular(cobranca.Valor, contato.TaxaJuros, contato.TaxaJurosMensal, cobranca.DataVencimento, agora).ExpiraEm;
            // Minimo de 1 hora: disparo feito as 23:50 de um dia vencido nao pode sair com um Pix
            // que expira em 10 minutos.
            // O QR do Asaas continua pagavel depois do vencimento; quem faz valer esta validade e
            // a BaixaCobrancaPix, cancelando no Asaas o que passou dela. A order do Mercado Pago
            // expira sozinha (expiration_time).
            if (expiraEm < agora.AddHours(1)) expiraEm = agora.AddHours(1);

            var nome = string.IsNullOrWhiteSpace(contato.NomeCliente) ? contato.NomeContato : contato.NomeCliente;
            // Empresa na frente: na conta da plataforma o recebedor que o banco mostra e a Contact
            // Solution, e so a descricao diz ao cliente de quem e a cobranca.
            var descricao = $"{(nomeEmpresa == null ? "" : nomeEmpresa + " - ")}Fatura{(string.IsNullOrWhiteSpace(nome) ? "" : " de " + nome)} - venc. {cobranca.DataVencimento.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
            try
            {
                // Contato sem documento (a Sebrecon nao tem o dos clientes) vai para o cliente
                // padrao da empresa; o nome dele continua na descricao da cobranca.
                var nomePagador = string.IsNullOrWhiteSpace(nome) ? contato.Telefone : nome!;
                var pagador = DocumentoHelper.CpfCnpjValido(contato.CpfCnpj)
                    ? new PagadorPix(nomePagador, contato.CpfCnpj!, contato.Email)
                    // O Mercado Pago nao exige documento do pagador, so e-mail (com fallback no
                    // servico): nada de cliente padrao.
                    : !provedor.ExigeCpfCnpjDoPagador
                        ? new PagadorPix(nomePagador, string.Empty, contato.Email)
                        : dados.CarteiraExterna || destino.NaPlataforma
                            ? pagadorExterno ?? throw new PixException("a empresa não tem CNPJ válido no cadastro para usar como cliente padrão.")
                            : await _pix.PagadorPadraoDaSubcontaAsync(dados.AsaasWalletId!);

                var naSubconta = destino.Tipo == TipoDestinoRecebimento.SubcontaAsaas;
                var naContaMercadoPago = destino.Tipo == TipoDestinoRecebimento.ContaMercadoPagoEmpresa;
                var pix = await provedor.CriarCobrancaAsync(new NovaCobrancaPix(
                    txid, cobranca.ValorCobrado.Value, expiraEm.Date, descricao, pagador,
                    naSubconta ? dados.AsaasWalletId : null, naSubconta ? divisao!.Repasse : null,
                    naContaMercadoPago ? tokenConta : null, naContaMercadoPago ? divisao!.Comissao : null));
                cobranca.Txid = txid;
                cobranca.PixIdExterno = pix.IdExterno;
                cobranca.PixCopiaECola = pix.PixCopiaECola;
                cobranca.PixExpiraEm = expiraEm;
                // No Mercado Pago o repasse gravado e o bruto: a taxa do Mercado Pago sai da parte da empresa.
                cobranca.ValorComissao = divisao?.Comissao;
                cobranca.ValorRepasse = divisao?.Repasse;
                cobranca.RecebidaNaPlataforma = destino.NaPlataforma;
                cobranca.Provedor = provedor.Nome;
                cobranca.LinkPagamentoExterno = pix.LinkExterno;
                preparada.LinkPagamento = _pix.LinkPagamento(txid);
                preparada.UrlQrCode = _pix.UrlQrCode(txid);
            }
            catch (PixException ex)
            {
                preparada.Erro = $"Pix não gerado: {ex.Message}";
                preparada.ErroTransitorio = EhTransitorio(ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Pix {Provedor}: erro inesperado ao gerar Pix do contato {ContatoId}", provedor.Nome, contato.Id);
                preparada.Erro = "Pix não gerado: erro inesperado ao falar com o provedor de pagamento.";
                preparada.ErroTransitorio = true;
            }
        }

        // Sem status e com excecao interna = nao conseguiu falar com o provedor (ver EnviarAsync dos
        // servicos). Sem status e sem excecao e configuracao ou dado errado: repetir nao adianta.
        private static bool EhTransitorio(PixException ex) =>
            ex.StatusHttp is null ? ex.InnerException != null : ex.StatusHttp == 429 || ex.StatusHttp >= 500;

        // Valor, vencimento e juros sao opcionais no cadastro do contato, mas sem eles o Pix sairia
        // com vencimento "hoje" e sem multa/juros, que ninguem combinou com o cliente. Zero vale
        // (contrato sem juros); so o campo em branco barra.
        public static string? FaltaDadoDeCobranca(Contato contato)
        {
            var faltando = new List<string>();
            if (!contato.ValorFatura.HasValue) faltando.Add("valor da fatura");
            if (!contato.DiaVencimento.HasValue) faltando.Add("dia de vencimento");
            if (!contato.TaxaJuros.HasValue) faltando.Add("taxa de juros (multa)");
            if (!contato.TaxaJurosMensal.HasValue) faltando.Add("juros ao mês");

            return faltando.Count == 0 ? null : string.Join(", ", faltando);
        }

        public async Task DescartarAsync(Guid empresaId, IEnumerable<CobrancaPreparada> naoEnviadas)
        {
            foreach (var preparada in naoEnviadas.Where(p => p.TemPix && p.Cobranca.PixIdExterno != null))
            {
                try
                {
                    var token = preparada.Cobranca.RecebidaNaPlataforma ? null : await TokenDaContaAsync(empresaId, preparada.Cobranca.Provedor);
                    await _provedores.Do(preparada.Cobranca.Provedor).CancelarCobrancaAsync(preparada.Cobranca.PixIdExterno!, token);
                }
                catch (Exception ex)
                {
                    // A CobrancaCliente nao e gravada, entao a consulta periodica nao volta a
                    // esse Pix: fica so no provedor, pendente. Ninguem recebeu o codigo, entao o
                    // risco e baixo; o log da o id para cancelar pelo painel.
                    _logger.LogWarning(ex, "Pix {Provedor}: nao foi possivel cancelar a cobranca {IdExterno} (txid {Txid}) de mensagem nao enviada (empresa {EmpresaId})",
                        preparada.Cobranca.Provedor, preparada.Cobranca.PixIdExterno, preparada.Cobranca.Txid, empresaId);
                }
            }
        }

        private async Task<string?> TokenDaContaAsync(Guid empresaId, string? provedor)
        {
            if (provedor != ProvedorCobranca.MercadoPago) return null;
            var dados = await _unitOfWork.DadosBancariosEmpresa.ObterPorEmpresa(empresaId);
            return ContaMercadoPagoEmpresa.Token(dados, _criptografia);
        }

        public List<ResultadoEnvioTemplate> AplicarNoLote(
            EnviarMensagemTemplateMetaLoteCommand command, Template? template, Dictionary<Guid, CobrancaPreparada>? preparadas)
        {
            var falhas = new List<ResultadoEnvioTemplate>();
            var telefones = command.Telefones ?? new List<string>();
            var contatosIds = command.ContatosIds ?? new List<string>();
            var botaoInformado = command.ParametrosButton?.Any(p => !string.IsNullOrWhiteSpace(p)) ?? false;
            var preencherBotao = template != null && PixNoTemplate.TemBotaoUrlDinamico(template) && !botaoInformado;
            var preencherCabecalho = template != null && PixNoTemplate.TemCabecalhoImagem(template)
                && string.IsNullOrWhiteSpace(command.ParametroHeaderMediaUrl);

            var novosTelefones = new List<string>();
            var novosContatosIds = new List<string>();

            for (var i = 0; i < telefones.Count; i++)
            {
                var contatoIdTexto = i < contatosIds.Count ? contatosIds[i] : null;
                CobrancaPreparada? preparada = null;
                if (preparadas != null && Guid.TryParse(contatoIdTexto, out var contatoId))
                    preparadas.TryGetValue(contatoId, out preparada);

                var erro = preparada?.Erro ?? PixNoTemplate.ErroDoBotaoSemPix(template, preparada, botaoInformado);
                if (erro == null)
                {
                    // Copia: a lista pode ser a global (compartilhada entre destinatarios).
                    var valores = command.ParametrosBodyDoDestinatario(i).ToList();
                    erro = AplicarNasVariaveis(valores, preparada);
                    if (erro == null && contatoIdTexto != null && preparada != null)
                        command.ParametrosBodyPorContato[contatoIdTexto] = valores;
                }

                if (erro != null)
                {
                    falhas.Add(new ResultadoEnvioTemplate { Sucesso = false, Erro = erro, ContatoId = contatoIdTexto!, Telefone = telefones[i] });
                    continue;
                }

                if (preparada != null && preparada.TemPix && contatoIdTexto != null)
                {
                    if (preencherBotao)
                        command.ParametrosButtonPorContato[contatoIdTexto] = new List<string> { preparada.Cobranca.Txid! };
                    if (preencherCabecalho)
                        command.HeaderMediaUrlPorContato[contatoIdTexto] = preparada.UrlQrCode!;
                }

                novosTelefones.Add(telefones[i]);
                if (i < contatosIds.Count) novosContatosIds.Add(contatosIds[i]);
            }

            command.Telefones = novosTelefones;
            if (command.ContatosIds != null) command.ContatosIds = novosContatosIds;
            return falhas;
        }

        private record CobrancaEmAbertoAplicada(List<string>? Valores, CobrancaPreparada? DoLink, CobrancaPreparada? DoBotao,
            string? Erro, bool ErroTransitorio);

        public async Task<List<ResultadoEnvioTemplate>> AplicarCobrancasEmAbertoAsync(
            EnviarMensagemTemplateMetaLoteCommand command, Template? template, DateTime agora)
        {
            var falhas = new List<ResultadoEnvioTemplate>();
            var telefones = command.Telefones ?? new List<string>();
            var contatosIds = command.ContatosIds ?? new List<string>();

            // Botao pela ultima cobranca: vale para todos os destinatarios, nao so os com marcador no corpo.
            var botaoDaUltima = command.ParametrosButton?.Contains(ResolvedorDeVariaveis.MarcadorBotaoUltimaCobrancaEmAberto) ?? false;

            string? ContatoDe(int i) => i < contatosIds.Count ? contatosIds[i] : null;
            var comMarcador = Enumerable.Range(0, telefones.Count)
                .Where(i => botaoDaUltima || command.ParametrosBodyDoDestinatario(i).Any(ResolvedorDeVariaveis.EhMarcadorDeCobrancaEmAberto))
                .ToHashSet();
            if (comMarcador.Count == 0) return falhas;

            var ids = comMarcador
                .Select(i => Guid.TryParse(ContatoDe(i), out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            var inicioMesAtual = new DateTime(agora.Year, agora.Month, 1);
            var inicioMesAnterior = inicioMesAtual.AddMonths(-1);
            var contatos = new Dictionary<Guid, Contato>();
            var cobrancas = new List<CobrancaCliente>();
            foreach (var lote in ids.Chunk(1000))
            {
                foreach (var contato in await _unitOfWork.Contato.ObterPorIds(command.IdEmpresa, lote))
                    contatos[contato.Id] = contato;
                // A ultima pode ser de qualquer mes; os marcadores por mes filtram em memoria (DoMes).
                cobrancas.AddRange(await _unitOfWork.CobrancaCliente.ObterEmAbertoDosContatos(command.IdEmpresa, lote,
                    botaoDaUltima ? null : inicioMesAnterior, botaoDaUltima ? null : inicioMesAtual.AddMonths(1)));
            }

            var botaoInformado = command.ParametrosButton?.Any(p => !string.IsNullOrWhiteSpace(p)) ?? false;
            var preencherBotao = template != null && PixNoTemplate.TemBotaoUrlDinamico(template) && !botaoInformado;
            var preencherCabecalho = template != null && PixNoTemplate.TemCabecalhoImagem(template)
                && string.IsNullOrWhiteSpace(command.ParametroHeaderMediaUrl);

            // Telefone2 repete o contato: a cobranca (e o Pix renovado) e uma so.
            var porContato = new Dictionary<string, CobrancaEmAbertoAplicada>(StringComparer.OrdinalIgnoreCase);
            var novosTelefones = new List<string>();
            var novosContatosIds = new List<string>();

            for (var i = 0; i < telefones.Count; i++)
            {
                var contatoIdTexto = ContatoDe(i);
                if (comMarcador.Contains(i))
                {
                    if (contatoIdTexto == null || !porContato.TryGetValue(contatoIdTexto, out var aplicada))
                    {
                        aplicada = Guid.TryParse(contatoIdTexto, out var contatoId) && contatos.TryGetValue(contatoId, out var contato)
                            ? await AplicarCobrancaEmAbertoAsync(command.ParametrosBodyDoDestinatario(i).ToList(), contato,
                                cobrancas.Where(c => c.ContatoId == contatoId).ToList(), inicioMesAtual, agora, botaoDaUltima)
                            : new CobrancaEmAbertoAplicada(null, null, null, "O contato não existe mais.", false);
                        if (contatoIdTexto != null) porContato[contatoIdTexto] = aplicada;
                    }

                    if (aplicada.Erro != null)
                    {
                        falhas.Add(new ResultadoEnvioTemplate
                        {
                            Sucesso = false,
                            Erro = aplicada.Erro,
                            TipoFalha = aplicada.ErroTransitorio ? TipoFalhaEnvio.Transitoria : TipoFalhaEnvio.Definitiva,
                            ContatoId = contatoIdTexto!,
                            Telefone = telefones[i]
                        });
                        continue;
                    }

                    command.ParametrosBodyPorContato[contatoIdTexto!] = aplicada.Valores!;
                    if (aplicada.DoBotao != null)
                        command.ParametrosButtonPorContato[contatoIdTexto!] = new List<string> { aplicada.DoBotao.Cobranca.Txid! };
                    else if (preencherBotao && aplicada.DoLink is { TemPix: true } doLink)
                        command.ParametrosButtonPorContato[contatoIdTexto!] = new List<string> { doLink.Cobranca.Txid! };

                    if (preencherCabecalho && (aplicada.DoLink ?? aplicada.DoBotao) is { TemPix: true } doQr)
                        command.HeaderMediaUrlPorContato[contatoIdTexto!] = doQr.UrlQrCode!;
                }

                novosTelefones.Add(telefones[i]);
                if (i < contatosIds.Count) novosContatosIds.Add(contatosIds[i]);
            }

            command.Telefones = novosTelefones;
            if (command.ContatosIds != null) command.ContatosIds = novosContatosIds;
            return falhas;
        }

        private async Task<CobrancaEmAbertoAplicada> AplicarCobrancaEmAbertoAsync(
            List<string> valores, Contato contato, List<CobrancaCliente> cobrancasDoContato, DateTime inicioMesAtual, DateTime agora,
            bool botaoDaUltima)
        {
            // Mais de uma no mesmo mes (reenvio de template que gera cobranca): vale a mais recente.
            CobrancaCliente? DoMes(DateTime inicio) => cobrancasDoContato
                .Where(c => c.DataVencimento >= inicio && c.DataVencimento < inicio.AddMonths(1))
                .OrderByDescending(c => c.DataVencimento)
                .ThenByDescending(c => c.DataCriacao)
                .FirstOrDefault();

            var preparadas = new Dictionary<Guid, CobrancaPreparada>();
            CobrancaPreparada? doLink = null;
            CobrancaPreparada? doBotao = null;

            // Pix antes dos valores, como os links: renovar recalcula o ValorCobrado.
            if (botaoDaUltima)
            {
                var ultima = cobrancasDoContato
                    .OrderByDescending(c => c.DataVencimento)
                    .ThenByDescending(c => c.DataCriacao)
                    .FirstOrDefault();
                if (ultima == null)
                    return new(null, null, null, "O contato não tem cobrança em aberto para o botão de pagamento.", false);

                doBotao = await GarantirPixAsync(ultima, contato, agora);
                if (doBotao.Erro != null) return new(null, null, null, doBotao.Erro, doBotao.ErroTransitorio);
                preparadas[ultima.Id] = doBotao;
            }

            // Links primeiro: renovar o Pix recalcula o ValorCobrado que o valor do mes passado usa.
            for (var i = 0; i < valores.Count; i++)
            {
                var mesAtual = valores[i] == ResolvedorDeVariaveis.MarcadorLinkCobrancaMesAtual;
                if (!mesAtual && valores[i] != ResolvedorDeVariaveis.MarcadorLinkCobrancaMesAnterior) continue;

                var inicio = mesAtual ? inicioMesAtual : inicioMesAtual.AddMonths(-1);
                var cobranca = DoMes(inicio);
                if (cobranca == null)
                    return new(null, null, null, $"O contato não tem cobrança em aberto com vencimento em {ResolvedorDeVariaveis.NomeDoMes(inicio).ToLowerInvariant()}/{inicio.Year}.", false);

                if (!preparadas.TryGetValue(cobranca.Id, out var preparada))
                {
                    preparada = await GarantirPixAsync(cobranca, contato, agora);
                    if (preparada.Erro != null) return new(null, null, null, preparada.Erro, preparada.ErroTransitorio);
                    preparadas[cobranca.Id] = preparada;
                }

                valores[i] = preparada.LinkPagamento!;
                doLink ??= preparada;
            }

            for (var i = 0; i < valores.Count; i++)
            {
                if (valores[i] != ResolvedorDeVariaveis.MarcadorValorMesAnterior) continue;

                var cobranca = DoMes(inicioMesAtual.AddMonths(-1));
                valores[i] = cobranca == null
                    ? ResolvedorDeVariaveis.FormatarValorAtualizadoMesAnterior(contato, agora)
                    : ResolvedorDeVariaveis.FormatarValor(preparadas.TryGetValue(cobranca.Id, out var preparada) && preparada.Cobranca.ValorCobrado.HasValue
                        ? preparada.Cobranca.ValorCobrado.Value
                        : CalculoCobrancaPix.ValorAtualizado(cobranca.Valor, contato.TaxaJuros, contato.TaxaJurosMensal, cobranca.DataVencimento, agora));

                if (string.IsNullOrEmpty(valores[i]))
                    return new(null, null, null, "O cadastro do contato está sem valor da fatura.", false);
            }

            return new(valores, doLink, doBotao, null, false);
        }

        public string? AplicarNasVariaveis(List<string> valores, CobrancaPreparada? preparada)
        {
            for (var i = 0; i < valores.Count; i++)
            {
                var valor = valores[i];
                if (valor != ResolvedorDeVariaveis.MarcadorPixCopiaECola && valor != ResolvedorDeVariaveis.MarcadorLinkPagamento)
                    continue;

                if (preparada == null)
                    return "O template usa variável de Pix, mas não está marcado para gerar cobrança.";

                if (!preparada.TemPix)
                    return preparada.Erro
                        ?? "O template usa variável de Pix, mas a empresa não tem cobrança Pix ativa nos dados bancários.";

                valores[i] = valor == ResolvedorDeVariaveis.MarcadorPixCopiaECola
                    ? preparada.Cobranca.PixCopiaECola!
                    : preparada.LinkPagamento!;
            }

            return null;
        }
    }
}
