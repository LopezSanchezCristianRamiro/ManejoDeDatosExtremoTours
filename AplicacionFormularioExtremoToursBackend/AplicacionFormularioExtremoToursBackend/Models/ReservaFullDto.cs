using System;
using System.Collections.Generic;
using System.Linq;

namespace AplicacionFormularioExtremoToursBackend.Models
{
    public class ReservaFullDto
    {
        public long IdReserva { get; set; }
        public string? DocumentoURL { get; set; }
        public string? Contacto { get; set; }
        public string? Nota { get; set; }
        public decimal? Total { get; set; }
        public string? Hotel { get; set; }
        public int? Estado { get; set; }
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaFin { get; set; }
        public long? IdUsuario { get; set; }

        // NUEVO:
        public string EncargadoNombre { get; set; } = "";

        public List<string> Turistas { get; } = new();
        public string TuristasTexto => string.Join(", ", Turistas);
    }

}
