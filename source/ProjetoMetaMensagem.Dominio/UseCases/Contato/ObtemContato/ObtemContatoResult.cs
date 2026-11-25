using System;

namespace ProjetoMetaMensagem.Dominio.UseCases.Contato.ObtemContato
{
    public class ObtemContatoResult
    {
        public ObtemContatoResult(Entidades.Contato contato, Entidades.OrigemLead? origem = null)
        {
            Id = contato.Id;
            UsuarioId = contato.UsuarioId;
            EmpresaId = contato.EmpresaId;
            Telefone = contato.Telefone;
            Telefone2 = contato.Telefone2;
            NomeContato = contato.NomeContato;
            Email = contato.Email;
            NomeCliente = contato.NomeCliente;
            CpfCnpj = contato.CpfCnpj;
            DiaVencimento = contato.DiaVencimento;
            TaxaJuros = contato.TaxaJuros;
            TaxaJurosMensal = contato.TaxaJurosMensal;
            ValorFatura = contato.ValorFatura;
            DataCriacao = contato.DataCriacao;
            Ativo = contato.Ativo;
            DataInativacao = contato.DataInativacao;

            // Origem gravada na primeira mensagem de quem chegou por um anuncio Click-to-
            // WhatsApp (OrigemLead), mas nunca lida fora do momento da compra -- ate agora
            // ninguem via de qual anuncio um lead vinha. Null pra quem foi cadastrado
            // manualmente ou escreveu organicamente, sem passar por anuncio nenhum.
            OrigemAnuncio = origem?.Headline ?? origem?.SourceId;
            OrigemData = origem?.DataPrimeiroContato;
        }
        public Guid Id { get; set; }
        public Guid UsuarioId { get; set; }
        public Guid EmpresaId { get; set; }
        public string Telefone { get; set; }
        public string? Telefone2 { get; set; }
        public string? NomeContato { get; set; }
        public string? Email { get; set; }
        public string? NomeCliente { get; set; }
        public string? CpfCnpj { get; set; }
        public int? DiaVencimento { get; set; }
        public decimal? TaxaJuros { get; set; }
        public decimal? TaxaJurosMensal { get; set; }
        public decimal? ValorFatura { get; set; }
        public DateTime DataCriacao { get; set; }
        public bool Ativo { get; set; }
        public DateTime? DataInativacao { get; set; }
        public string? OrigemAnuncio { get; set; }
        public DateTime? OrigemData { get; set; }

        // Cobrancas ativas vencidas e nao pagas (tela Cobrancas de Clientes). Zero = em dia.
        public int CobrancasEmAtraso { get; set; }
        public decimal? ValorEmAtraso { get; set; }
        public DateTime? VencimentoMaisAntigoEmAtraso { get; set; }
    }
}
