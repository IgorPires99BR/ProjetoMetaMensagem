using Microsoft.Extensions.Logging;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.Servicos
{
    // Baixa automatica das cobrancas pagas por Pix (Mercado Pago ou Asaas, o que gerou cada uma).
    // Dois caminhos chegam aqui: o webhook do provedor (rapido) e a consulta periodica (rede de
    // seguranca: fila de webhook pausada, deploy no meio do aviso). Nos dois, o pagamento so e
    // aceito depois de reconsultar o provedor: o corpo do webhook nao basta (o endpoint e publico
    // e o txid aparece no link enviado ao cliente).
    //
    // Pago = so dar baixa. Nenhuma mensagem de confirmacao e enviada no WhatsApp (decisao do Igor).
    public interface IBaixaCobrancaPix
    {
        Task ProcessarWebhookAsync(IEnumerable<string> txids);
        Task ConsultarPendentesAsync();
    }

    public class BaixaCobrancaPix : IBaixaCobrancaPix
    {
        // Janela em que a consulta periodica ainda olha um Pix depois da validade.
        private static readonly TimeSpan ToleranciaAposExpirar = TimeSpan.FromHours(2);

        // O QR do Asaas continua pagavel por meses depois do vencimento, mas com o valor do dia do
        // envio (juros parados). Por isso, passada a validade, o Pix e trocado por outro com os
        // encargos do dia (cobranca ativa) ou cancelado (inativa). Folga de 30 min para nao mexer
        // num Pix pago no ultimo minuto e ainda nao liquidado.
        private static readonly TimeSpan CancelarAposExpirar = TimeSpan.FromMinutes(30);

        private readonly IUnitOfWork _unitOfWork;
        private readonly IProvedoresCobranca _provedores;
        private readonly ICriptografiaService _criptografia;
        private readonly INotificadorCobranca _notificador;
        private readonly IPreparadorCobrancaPix _preparadorPix;
        private readonly ILogger<BaixaCobrancaPix> _logger;

        public BaixaCobrancaPix(IUnitOfWork unitOfWork, IProvedoresCobranca provedores, ICriptografiaService criptografia,
                                INotificadorCobranca notificador, IPreparadorCobrancaPix preparadorPix, ILogger<BaixaCobrancaPix> logger)
        {
            _unitOfWork = unitOfWork;
            _provedores = provedores;
            _criptografia = criptografia;
            _notificador = notificador;
            _preparadorPix = preparadorPix;
            _logger = logger;
        }

        public async Task ProcessarWebhookAsync(IEnumerable<string> txids)
        {
            foreach (var txid in txids.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct())
            {
                var cobranca = await _unitOfWork.CobrancaCliente.ObterPorTxid(txid);
                // Cobranca da conta da plataforma que nao e nossa (criada no painel): ignora.
                if (cobranca == null) continue;

                await ConferirAsync(cobranca, podeCancelar: false);
            }
        }

        public async Task ConsultarPendentesAsync()
        {
            var pendentes = (await _unitOfWork.CobrancaCliente.ObterPendentesComPix(HorarioBrasilia.Agora() - ToleranciaAposExpirar)).ToList();
            if (pendentes.Count == 0) return;

            var baixadas = 0;
            foreach (var cobranca in pendentes)
            {
                if (await ConferirAsync(cobranca, podeCancelar: true)) baixadas++;
            }

            _logger.LogInformation("Pix: consulta periodica conferiu {Total} cobranca(s) pendente(s), {Baixadas} baixada(s).", pendentes.Count, baixadas);
        }

        private async Task<bool> ConferirAsync(CobrancaCliente cobranca, bool podeCancelar)
        {
            // Sem PixIdExterno = Pix da Transfeera/Itau, que nenhum provedor atual conhece.
            if (!StatusCobrancaCliente.EmAberto(cobranca.Status) || string.IsNullOrEmpty(cobranca.PixIdExterno)) return false;

            try
            {
                // Sempre o provedor que gerou o Pix, nao o ativo; e a conta onde a order foi criada.
                var provedor = _provedores.Do(cobranca.Provedor);
                var tokenConta = !cobranca.RecebidaNaPlataforma && cobranca.Provedor == ProvedorCobranca.MercadoPago
                    ? ContaMercadoPagoEmpresa.Token(await _unitOfWork.DadosBancariosEmpresa.ObterPorEmpresa(cobranca.EmpresaId), _criptografia)
                    : null;
                var consulta = await provedor.ConsultarCobrancaAsync(cobranca.PixIdExterno, tokenConta);
                if (!consulta.Paga)
                {
                    if (podeCancelar && cobranca.PixExpiraEm.HasValue && HorarioBrasilia.Agora() > cobranca.PixExpiraEm.Value + CancelarAposExpirar)
                    {
                        if (cobranca.Ativo && await RenovarAsync(cobranca)) return false;

                        if (consulta.Pendente && StatusCobrancaCliente.EmAberto(cobranca.Status))
                        {
                            await provedor.CancelarCobrancaAsync(cobranca.PixIdExterno, tokenConta);
                            _logger.LogInformation("Pix {Provedor}: cobranca {CobrancaId} expirada sem pagamento, cancelada no provedor ({IdExterno}).",
                                provedor.Nome, cobranca.Id, cobranca.PixIdExterno);
                        }
                    }
                    return false;
                }

                var alteradas = await _unitOfWork.CobrancaCliente.BaixarPix(
                    cobranca.Id, consulta.PagoEm ?? HorarioBrasilia.Agora(), consulta.ValorPago!.Value, consulta.EndToEndId);

                if (alteradas > 0)
                {
                    _logger.LogInformation("Pix {Provedor}: cobranca {CobrancaId} paga ({IdExterno}, R$ {Valor}).",
                        provedor.Nome, cobranca.Id, cobranca.PixIdExterno, consulta.ValorPago);
                    await _notificador.NotificarCobrancaAtualizadaAsync(cobranca.EmpresaId, cobranca.Id, StatusCobrancaCliente.Paga);
                }
                return alteradas > 0;
            }
            catch (Exception ex)
            {
                // Uma cobranca com problema nao pode parar a conferencia das outras; a proxima
                // rodada tenta de novo.
                _logger.LogWarning(ex, "Pix: falha ao conferir a cobranca {CobrancaId} ({IdExterno}).", cobranca.Id, cobranca.PixIdExterno);
                return false;
            }
        }

        // Cobranca vencida continua pagavel (decisao do Igor, 2026-11-25): o Pix vencido da lugar a
        // outro, no mesmo link, com multa e juros do dia, valido ate o fim do dia. false = nao da
        // para renovar (contato inativo, empresa sem Pix) e o Pix antigo ainda nao foi mexido.
        private async Task<bool> RenovarAsync(CobrancaCliente cobranca)
        {
            var contato = (await _unitOfWork.Contato.ObterPorIds(cobranca.EmpresaId, new[] { cobranca.ContatoId })).FirstOrDefault();
            if (contato == null || !contato.Ativo) return false;

            var dados = await _unitOfWork.DadosBancariosEmpresa.ObterPorEmpresa(cobranca.EmpresaId);
            if (dados == null || !dados.CobrancaPixAtiva) return false;

            var pixAnterior = cobranca.PixIdExterno;
            var preparada = await _preparadorPix.GarantirPixAsync(cobranca, contato, HorarioBrasilia.Agora());

            // Daqui em diante o Pix antigo ja foi tratado (cancelado, ou pago e baixado): um erro
            // so adia a renovacao para a proxima rodada, sem cancelar de novo.
            if (preparada.Erro != null)
                _logger.LogWarning("Pix: cobranca {CobrancaId} vencida nao foi renovada ({IdExterno}): {Erro}", cobranca.Id, pixAnterior, preparada.Erro);
            else
                _logger.LogInformation("Pix: cobranca {CobrancaId} vencida renovada com encargos do dia ({Anterior} -> {Novo}, R$ {Valor}).",
                    cobranca.Id, pixAnterior, cobranca.PixIdExterno, cobranca.ValorCobrado);

            return true;
        }
    }
}
