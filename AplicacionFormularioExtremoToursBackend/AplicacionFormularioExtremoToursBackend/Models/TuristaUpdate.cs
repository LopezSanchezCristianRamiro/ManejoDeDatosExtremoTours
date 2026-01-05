namespace AplicacionFormularioExtremoToursBackend.Models
{
    public class TuristaUpdate
    {
        public long? IdTurista { get; set; }
        public long? IdPersona { get; set; }

        // Persona
        public string? Nombres { get; set; }
        public string? PrimerApellido { get; set; }
        public string? SegundoApellido { get; set; }
        public string? CI { get; set; } // compat

        // Turista
        public string? Nacionalidad { get; set; }
        public string? DocumentoIdentidad { get; set; }
        public string? RestriccionAlimento { get; set; }
    }
}
