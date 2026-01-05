using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using System;

namespace AplicacionFormularioExtremoToursBackend.Models
{
    [Table("vw_reserva_full")]
    public class VwReservaFull : BaseModel
    {
        [PrimaryKey("idReserva")] public long IdReserva { get; set; }

        [Column("contacto")] public string Contacto { get; set; } = "";
        [Column("nota")] public string? Nota { get; set; }
        [Column("total")] public decimal Total { get; set; }
        [Column("hotel")] public string? Hotel { get; set; }
        [Column("estado")] public short Estado { get; set; }
        [Column("fechaInicio")] public DateTime FechaInicio { get; set; }
        [Column("fechaFin")] public DateTime FechaFin { get; set; }

        [Column("idUsuario")] public long IdUsuario { get; set; }
        [Column("nombreUsuario")] public string NombreUsuario { get; set; } = "";
        [Column("correoElectronico")] public string CorreoElectronico { get; set; } = "";

        [Column("idPersonaUsuario")] public long? IdPersonaUsuario { get; set; }
        [Column("nombresUsuario")] public string? NombresUsuario { get; set; }
        [Column("apellidoUsuario")] public string? ApellidoUsuario { get; set; }

        [Column("idTurista")] public long? IdTurista { get; set; }
        [Column("nombresTurista")] public string? NombresTurista { get; set; }
        [Column("apellidoTurista")] public string? ApellidoTurista { get; set; }
        [Column("nacionalidad")] public string? Nacionalidad { get; set; }
        [Column("documentoIdentidad")] public string? DocumentoIdentidad { get; set; }
        [Column("restriccionAlimento")] public string? RestriccionAlimento { get; set; }
    }
}
