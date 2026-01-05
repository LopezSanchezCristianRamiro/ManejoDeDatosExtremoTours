using System;

namespace AplicacionFormularioExtremoToursBackend.Models
{
    public class ReservaUpdate
    {
        public long IdReserva { get; set; }

        // Compat anteriores
        public string? Plan { get; set; }
        public DateTime? Fecha { get; set; }
        public decimal? MontoTotal { get; set; }
        public string? Notas { get; set; }

        // Campos REALES de tu tabla
        public string? Contacto { get; set; }
        public string? Nota { get; set; }
        public decimal? Total { get; set; }
        public string? Hotel { get; set; }
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaFin { get; set; }
    }
}
