using System;
using System.Collections.Generic;

namespace AplicacionFormularioExtremoToursBackend.Models
{
    public class ReservaConTuristasDto
    {
        public long IdReserva { get; set; }
        public string? Codigo { get; set; } // opcional

        // ===== Campos REALES de tu tabla 'reserva' =====
        public string? Contacto { get; set; }
        public string? Nota { get; set; }
        public decimal? Total { get; set; }
        public string? Hotel { get; set; }
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaFin { get; set; }

        // ===== Compatibilidad con versión anterior (por si algo aún lo usa) =====
        public string? Plan { get; set; }
        public DateTime? Fecha { get; set; }
        public decimal? MontoTotal { get; set; }
        public string? Notas { get; set; }

        public List<TuristaItemDto> Turistas { get; set; } = new();
    }

    public class TuristaItemDto
    {
        public long IdTurista { get; set; }
        public long? IdPersona { get; set; }

        // Datos desde 'persona'
        public string? Nombres { get; set; }
        public string? PrimerApellido { get; set; }
        public string? SegundoApellido { get; set; }
        public string? CI { get; set; }   // alias de DocumentoIdentidad si aplica

        // Datos desde 'turista'
        public string? Nacionalidad { get; set; }
        public string? DocumentoIdentidad { get; set; }
        public string? RestriccionAlimento { get; set; }

        // Compatibilidad (por si alguna UI usa esto)
        public string? NombreCompleto { get; set; }
    }
}
