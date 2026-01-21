using AplicacionFormularioExtremoTours.Models;
using AplicacionFormularioExtremoToursBackend.Models;
using AplicacionFormularioExtremoToursBackend.Models.Db;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AplicacionFormularioExtremoToursBackend.Abstractions
{
    public interface ISupabaseService
    {
        Task InitializeAsync(string url, string anonKey);
        Task<bool> ActualizarPasswordAsync(long idUsuario, string passwordHash);
        Task<(long idPersona, long idUsuario)> CrearUsuarioYPersonaPorRpcAsync(
    string nombres,
    string primerApellido,
    string? segundoApellido,
    string? ci,
    string nombreUsuario,
    string correo,
    string hashBCrypt,
    string rol);
        Task<long?> LoginAsync(string nombreUsuario, string password);
        Task<PerfilDto?> ObtenerPerfilAsync(long idUsuario);
        Task<List<ReservaFullDto>> ObtenerReservasConTuristasAsync();
        Task<List<VwReservaFull>> GetReservasFullAsync();
        Task BorrarReservaPorRpcAsync(long idReserva);
        Task<long> InsertarReservaAsync(ReservaRow row);
        Task<long> InsertarPersonaAsync(PersonaRow row);
        Task<long> InsertarTuristaAsync(TuristaRow row);
        Task<ReservaConTuristasDto> ObtenerReservaConTuristasPorIdAsync(long idReserva);

        Task<bool> ActualizarEstadoReservaAsync(long idReserva, int nuevoEstado);
        // NUEVO: actualizar cabecera de reserva
        Task<bool> ActualizarReservaAsync(ReservaUpdate update);

        // NUEVO: reemplazar la lista de turistas (delete + insert/upsert)
        Task<bool> ReemplazarTuristasDeReservaAsync(long idReserva, List<TuristaUpdate> turistas, IEnumerable<long> idsEliminar);
        Task<bool> ActualizarDocumentoReservaEnSitioAsync(long idReserva);
        // Usuarios + Persona
        Task<List<UserPersonaVM>> ObtenerUsuariosConPersonaAsync(string filtro = "", bool verInactivos = false);
        Task<bool> ActivarUsuarioAsync(long idUsuario);

        Task<bool> BorrarUsuarioAsync(long idUsuario);                   // soft-delete: estado = 0
        Task<bool> ActualizarUsuarioYPersonaAsync(UserPersonaVM model);  // update en ambas tablas (sin tocar estado)
        Task<string?> GenerarDocumentoReservaAsync(long idReserva, string detallePlan, string noIncluye, string recomendaciones, string itinerarioPlano);
        Task ActualizarReservaDocumentoUrlAsync(long idReserva, string documentoUrl);


        Task<(long idReserva, long idTurista)> CrearReservaConTuristaAsync(
            long idUsuario,
            string contacto, string? nota, decimal total, string? hotel,
            DateTime fechaInicio, DateTime fechaFin,
            string tNombres, string tPrimerApellido, string? tSegundoApellido,
            string tCi, string tNacionalidad, string tDocumento, string? tRestriccion);
        Task<long> InsertarUsuarioAsync(UsuarioRow row);
        Task<long> CrearPersonaAsync(Persona p);
        Task<long> CrearUsuarioAsync(Usuario u);

        Task<ReservaRow?> ObtenerReservaPorIdAsync(long idReserva);
    }
}
