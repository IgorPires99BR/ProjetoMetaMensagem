using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.Interfaces.Repositorios
{
    public class RelatorioMensagemDto
    {
        public string Direcao { get; set; } = string.Empty; // "Enviada" ou "Recebida"
        public string NumeroOrigem { get; set; } = string.Empty;
        public string NumeroDestino { get; set; } = string.Empty;
        public string Conteudo { get; set; } = string.Empty;
        public DateTime DataHora { get; set; }
        public string? Status { get; set; }
        // De onde saiu o disparo (ver OrigemDisparo). Nulo pra mensagem "Recebida" -- nao ha
        // origem de disparo pra uma mensagem que o contato mandou.
        public string? Origem { get; set; }
        // Erro que a Meta devolve no webhook quando a entrega falha depois de aceita, ou o aviso
        // de envio incerto da fila. Sem isso o relatorio so dizia "falhou", sem o porque.
        public string? MotivoFalha { get; set; }
        // Nome de quem enviou pelo Disparador ou pelo Chat manual; "SISTEMA" nos envios
        // automaticos (agendamento, flow, gatilho). Nulo na mensagem recebida.
        public string? Usuario { get; set; }

        // O admin da plataforma ve o historico de todas as empresas na mesma lista.
        public string? NomeEmpresa { get; set; }
        // Contato do outro lado da conversa (destino na enviada, remetente na recebida).
        public string? NomeContato { get; set; }
    }

    // Filtro de situacao do relatorio de mensagens. StatusEntrega comeca nulo (aceita pela Meta) e o
    // webhook troca por sent/delivered/read/failed; envio incerto da fila fica nulo com MotivoFalha.
    public static class SituacaoRelatorioMensagem
    {
        public const string Enviadas = "ENVIADAS";
        public const string Recebidas = "RECEBIDAS";
        public const string ComErro = "ERRO";
        public const string Incertas = "INCERTAS";
        public const string AguardandoEntrega = "AGUARDANDO";
        // Lida tambem foi entregue: o webhook sobrescreve delivered com read.
        public const string Entregues = "ENTREGUES";
        public const string Lidas = "LIDAS";

        public static readonly string[] Todas = { Enviadas, Recebidas, ComErro, Incertas, AguardandoEntrega, Entregues, Lidas };
    }

    public class GastoEmpresaMesDto
    {
        public Guid EmpresaId { get; set; }
        public string NomeEmpresa { get; set; } = string.Empty;
        public int Ano { get; set; }
        public int Mes { get; set; }
        public string Categoria { get; set; } = string.Empty;
        public int Quantidade { get; set; }
        public decimal GastoEstimado { get; set; }
    }

    public class EngajamentoEmpresaDto
    {
        public Guid EmpresaId { get; set; }
        public string NomeEmpresa { get; set; } = string.Empty;
        public int Enviados { get; set; }
        public int Visualizaram { get; set; }
        public int Responderam { get; set; }
    }

    public class PrecoCategoriaDto
    {
        public string Categoria { get; set; } = string.Empty;
        public decimal PrecoUnitario { get; set; }
        public string Moeda { get; set; } = "BRL";
    }

    public interface IRelatorioRepository
    {
        // empresaId nulo = todas as empresas (admin da plataforma). situacao: ver SituacaoRelatorioMensagem; nula = todas.
        Task<List<RelatorioMensagemDto>> ListarMensagens(Guid? empresaId, DateTime? dataInicio, DateTime? dataFim, string? situacao,
            int pagina, int tamanhoPagina);

        // EmpresaId nulo = todas as empresas (uso restrito a admin, checado no handler).
        Task<List<GastoEmpresaMesDto>> ListarGastoPorEmpresaMes(Guid? empresaId, DateTime? dataInicio, DateTime? dataFim);

        Task<List<EngajamentoEmpresaDto>> ListarEngajamento(Guid? empresaId, DateTime? dataInicio, DateTime? dataFim);

        Task<List<PrecoCategoriaDto>> ListarPrecosCategoria();

        Task AtualizarPrecoCategoria(string categoria, decimal precoUnitario);
    }
}
