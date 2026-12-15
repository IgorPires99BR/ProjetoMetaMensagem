using System;
using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;
using ProjetoMetaMensagem.Dominio.UseCases.Contato.CriaContato;
using ProjetoMetaMensagem.Dominio.UseCases.Contato.AlteraContato;

namespace ProjetoMetaMensagem.Dominio.Entidades
{
    public class Contato
    {
        // Gera o Id aqui (mesmo padrao do HistoricoDisparo) porque o INSERT grava a coluna Id:
        // a importacao em lote monta o contato por este construtor e, sem isso, todos sairiam
        // com Guid.Empty e colidiriam na chave primaria a partir do segundo.
        // Ao ler do banco nao atrapalha: o Dapper sobrescreve com o valor da linha.
        public Contato()
        {
            Id = Guid.NewGuid();
        }

        // Dados de cobranca (vencimento, juros, fatura) sao opcionais no cadastro e ficam nulos
        // quando nao informados. Antes caiam em defaults (dia 20, 2%, R$ 405) e todo contato
        // parecia pronto para cobrar com um valor que ninguem digitou. A exigencia agora fica
        // na hora de gerar o Pix no Asaas (PreparadorCobrancaPix.FaltaDadoDeCobranca).

        public Contato(CriaContatoCommand command)
        {
            Id = Guid.NewGuid();
            UsuarioId = command.UsuarioId;
            EmpresaId = command.EmpresaId;
            Telefone = Helpers.TelefoneHelper.CorrigirDdiInvertido(command.Telefone);
            Telefone2 = NormalizarTelefone2(command.Telefone2);
            NomeContato = command.NomeContato;
            Email = command.Email;
            NomeCliente = command.NomeCliente;
            CpfCnpj = Helpers.DocumentoHelper.SoDigitos(command.CpfCnpj);
            DiaVencimento = command.DiaVencimento;
            TaxaJuros = command.TaxaJuros;
            TaxaJurosMensal = command.TaxaJurosMensal;
            ValorFatura = command.ValorFatura;
            DataCriacao = DateTime.Now;
        }

        public Contato(AlteraContatoCommand command)
        {
            Id = command.Id;
            UsuarioId = command.UsuarioId;
            EmpresaId = command.EmpresaId;
            Telefone = Helpers.TelefoneHelper.CorrigirDdiInvertido(command.Telefone);
            Telefone2 = NormalizarTelefone2(command.Telefone2);
            NomeContato = command.NomeContato;
            Email = command.Email;
            NomeCliente = command.NomeCliente;
            CpfCnpj = Helpers.DocumentoHelper.SoDigitos(command.CpfCnpj);
            DiaVencimento = command.DiaVencimento;
            TaxaJuros = command.TaxaJuros;
            TaxaJurosMensal = command.TaxaJurosMensal;
            ValorFatura = command.ValorFatura;
            DataCriacao = DateTime.Now;
        }

        // O front manda "" quando o campo fica em branco; grava NULL pra o disparo nao tentar
        // enviar para um numero vazio.
        private static string? NormalizarTelefone2(string? telefone2) =>
            string.IsNullOrWhiteSpace(telefone2) ? null : Helpers.TelefoneHelper.CorrigirDdiInvertido(telefone2.Trim());

        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid UsuarioId { get; set; }

        [ForeignKey("UsuarioId")]
        public Usuario Usuario { get; set; }

        // Vinculo direto com a empresa (alem de UsuarioId, que continua sendo "quem cadastrou").
        // Antes o escopo por empresa so existia via JOIN em Usuario; agora e coluna propria.
        [Required]
        public Guid EmpresaId { get; set; }

        [Required] // Único obrigatório conforme regra de negócio
        [MaxLength(50)]
        public string Telefone { get; set; }

        // Segundo numero do mesmo contato (ex: dois socios, marido e mulher): os disparos saem
        // para os dois numeros, mas a cobranca continua uma so por contato.
        [MaxLength(50)]
        public string? Telefone2 { get; set; }

        // Nome de quem atende esse numero de WhatsApp (pode ser diferente do titular da fatura).
        [MaxLength(255)]
        public string? NomeContato { get; set; }

        [MaxLength(255)]
        public string? Email { get; set; }

        // Nome de quem deve a fatura (o "cliente" no sentido financeiro) -- so preenchido por
        // quem usa esse conceito (ex: Sebrecon). Pode ser o mesmo nome de NomeContato ou nao.
        [MaxLength(255)]
        public string? NomeCliente { get; set; }

        // CPF/CNPJ de quem deve a fatura, so digitos. Opcional no cadastro, mas sem ele o Pix
        // nao e gerado: o Asaas so cria cobranca para cliente com documento.
        [MaxLength(14)]
        public string? CpfCnpj { get; set; }

        public int? DiaVencimento { get; set; }

        public decimal? TaxaJuros { get; set; }

        public decimal? TaxaJurosMensal { get; set; }

        public decimal? ValorFatura { get; set; }

        public DateTime DataCriacao { get; set; }

        // Exclusao logica (BD/56): contato com historico nao pode ser apagado, entao "excluir"
        // so inativa. Inativo some das listas e nao recebe disparo de agendamento/campanha.
        public bool Ativo { get; set; } = true;

        public DateTime? DataInativacao { get; set; }
    }
}
