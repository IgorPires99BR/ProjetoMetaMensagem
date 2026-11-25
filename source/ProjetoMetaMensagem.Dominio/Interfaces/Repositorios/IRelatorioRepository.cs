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
        Task<List<RelatorioMensagemDto>> ListarMensagens(Guid empresaId, DateTime? dataInicio, DateTime? dataFim, int pagina, int tamanhoPagina);

        // EmpresaId nulo = todas as empresas (uso restrito a admin, checado no handler).
        Task<List<GastoEmpresaMesDto>> ListarGastoPorEmpresaMes(Guid? empresaId, DateTime? dataInicio, DateTime? dataFim);

        Task<List<EngajamentoEmpresaDto>> ListarEngajamento(Guid? empresaId, DateTime? dataInicio, DateTime? dataFim);

        Task<List<PrecoCategoriaDto>> ListarPrecosCategoria();

        Task AtualizarPrecoCategoria(string categoria, decimal precoUnitario);
    }
}
