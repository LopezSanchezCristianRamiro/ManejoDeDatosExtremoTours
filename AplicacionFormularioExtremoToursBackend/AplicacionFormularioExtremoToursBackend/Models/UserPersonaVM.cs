using System.Linq;

namespace AplicacionFormularioExtremoTours.Models
{
    public class UserPersonaVM
    {
        // PKs
        public long IdUsuario { get; set; }
        public long IdPersona { get; set; }

        // usuario
        public string? NombreUsuario { get; set; }
        public string? CorreoElectronico { get; set; }
        public string? Rol { get; set; }
        public short? Estado { get; set; } = 1; // solo lectura en UI

        // persona
        public string? Nombres { get; set; }
        public string? PrimerApellido { get; set; }
        public string? SegundoApellido { get; set; }
        public string? Ci { get; set; }

        // Derivado
        public string NombreCompleto =>
            string.Join(" ", new[] { Nombres, PrimerApellido, SegundoApellido }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
    }
}
