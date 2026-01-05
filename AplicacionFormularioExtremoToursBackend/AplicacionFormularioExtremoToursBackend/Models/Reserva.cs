using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using System;

namespace AplicacionFormularioExtremoToursBackend.Models
{
    [Table("reserva")]
    public class Reserva : BaseModel
    {
        [PrimaryKey("idReserva")]
        public long IdReserva { get; set; }

        [Column("contacto")] public string Contacto { get; set; } = "";
        [Column("nota")] public string? Nota { get; set; }
        [Column("total")] public decimal Total { get; set; }
        [Column("hotel")] public string? Hotel { get; set; }
        [Column("estado")] public short Estado { get; set; } = 1;
        [Column("fechaInicio")] public DateTime FechaInicio { get; set; }
        [Column("fechaFin")] public DateTime FechaFin { get; set; }
        [Column("idUsuario")] public long IdUsuario { get; set; }       
        [Column("documentoURL")] public string? DocumentoURL { get; set; }

    }
}
