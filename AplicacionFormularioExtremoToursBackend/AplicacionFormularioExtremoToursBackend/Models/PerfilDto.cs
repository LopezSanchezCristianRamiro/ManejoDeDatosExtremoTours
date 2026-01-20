// Models/PerfilDto.cs
namespace AplicacionFormularioExtremoToursBackend.Models
{
    public class PerfilDto
    {
        public string NombreUsuario { get; set; } = "";
        public string Correo { get; set; } = "";
        public string Nombres { get; set; } = "";
        public string Apellidos { get; set; } = "";
        public string CI { get; set; } = "";
        public string? Rol { get; set; }   // <- NUEVO
        public short? Estado { get; set; }
    }
}
