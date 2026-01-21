// Services/SupabaseService.cs
using AplicacionFormularioExtremoTours.Models;
using AplicacionFormularioExtremoToursBackend.Abstractions;
using AplicacionFormularioExtremoToursBackend.Models;
using AplicacionFormularioExtremoToursBackend.Models.Db;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Supabase;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Supabase.Postgrest.Constants;
using GDriveFile = Google.Apis.Drive.v3.Data.File;
using IOFile = System.IO.File;
using Pg = Supabase.Postgrest;
// ================== ALIAS AÑADIDOS (no se quita nada de arriba) ==================
// Evitan ambigüedades pero no eliminan tus using originales.
using SbClient = Supabase.Client;
// ================================================================================

namespace AplicacionFormularioExtremoToursBackend.Services
{
    public class SupabaseService : ISupabaseService
    {
        // (cambiamos el tipo al alias, pero seguimos usando la misma variable)
        private SbClient? _client;
        private readonly string _oauthClientSecretPath;
        private readonly string _driveFolderId;

        public SupabaseService(SbClient client, string oauthClientSecretPath, string driveFolderId = "")
        {
            _client = client;
            _oauthClientSecretPath = oauthClientSecretPath;
            _driveFolderId = driveFolderId;
        }

        public async Task InitializeAsync(string url, string anonKey)
        {
            var options = new SupabaseOptions { AutoConnectRealtime = false };
            _client = new SbClient(url, anonKey, options);
            await _client.InitializeAsync();
        }

        private SbClient ClientOrThrow()
        {
            if (_client is null)
                throw new InvalidOperationException("SupabaseService no inicializado. Llama InitializeAsync primero.");
            return _client;
        }

        public async Task<long?> LoginAsync(string nombreUsuario, string password)
        {
            var client = ClientOrThrow();

            var payload = new Dictionary<string, object>
            {
                { "p_user", nombreUsuario },
                { "p_pass", password }
            };

            var rpc = await client.Rpc("rpc_login", payload);
            var content = rpc?.Content;

            if (string.IsNullOrWhiteSpace(content))
                return null;

            if (long.TryParse(content, out var idPlano))
                return idPlano;

            try
            {
                using var doc = JsonDocument.Parse(content);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("rpc_login", out var val) &&
                    val.TryGetInt64(out var idObj))
                    return idObj;
            }
            catch { /* ignore */ }

            return null;
        }

        public async Task<List<VwReservaFull>> GetReservasFullAsync()
        {
            var client = ClientOrThrow();
            var resp = await client.From<VwReservaFull>().Select("*").Get();
            return resp.Models ?? new List<VwReservaFull>();
        }

        public async Task<(long idReserva, long idTurista)> CrearReservaConTuristaAsync(
            long idUsuario,
            string contacto, string? nota, decimal total, string? hotel,
            DateTime fechaInicio, DateTime fechaFin,
            string tNombres, string tPrimerApellido, string? tSegundoApellido,
            string tCi, string tNacionalidad, string tDocumento, string? tRestriccion)
        {
            var client = ClientOrThrow();

            var payload = new Dictionary<string, object>
            {
                { "p_idusuario", idUsuario },
                { "p_contacto", contacto },
                { "p_nota", nota },
                { "p_total", total },
                { "p_hotel", hotel },
                { "p_fechainicio", fechaInicio.ToString("yyyy-MM-dd") },
                { "p_fechafin",   fechaFin.ToString("yyyy-MM-dd") },
                { "t_nombres", tNombres },
                { "t_primerapellido", tPrimerApellido },
                { "t_segundoapellido", tSegundoApellido },
                { "t_ci", tCi },
                { "t_nacionalidad", tNacionalidad },
                { "t_doc", tDocumento },
                { "t_restriccion", tRestriccion }
            };

            var rpc = await client.Rpc("rpc_crear_reserva_con_turista", payload);
            var txt = rpc.Content ?? "[]";

            using var doc = JsonDocument.Parse(txt);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                var row = root[0];
                long idReserva = row.GetProperty("idReserva").GetInt64();
                long idTurista = row.GetProperty("idTurista").GetInt64();
                return (idReserva, idTurista);
            }

            throw new Exception("No se pudo obtener idReserva / idTurista del RPC.");
        }

        public async Task<long> CrearPersonaAsync(Persona p)
        {
            var resp = await ClientOrThrow().From<Persona>().Insert(p, new Pg.QueryOptions());
            var created = resp.Models?.FirstOrDefault()
                          ?? throw new Exception("No se pudo insertar la persona.");
            return created.IdPersona;
        }

        public async Task<long> CrearUsuarioAsync(Usuario u)
        {
            var resp = await ClientOrThrow().From<Usuario>().Insert(u, new Pg.QueryOptions());
            var created = resp.Models?.FirstOrDefault()
                          ?? throw new Exception("No se pudo insertar el usuario.");
            return created.IdUsuario;
        }

        public async Task<PerfilDto?> ObtenerPerfilAsync(long idUsuario)
        {
            // 1) Primero traemos al usuario, incluyendo el ESTADO
            var userResp = await ClientOrThrow()
                .From<UsuarioRow>()
                .Select("idUsuario,nombreUsuario,correoElectronico,idPersona,rol,estado")
                .Filter("idUsuario", Pg.Constants.Operator.Equals, idUsuario)
                .Get();

            var usuario = userResp.Models.FirstOrDefault();
            if (usuario == null) return null;

            // 2) Luego, si tiene persona asociada, traemos sus datos
            PersonaRow? persona = null;
            if (usuario.IdPersona.HasValue)
            {
                var personaResp = await ClientOrThrow()
                    .From<PersonaRow>()
                    .Select("idPersona,nombres,primerApellido,segundoApellido,ci")
                    .Filter("idPersona", Pg.Constants.Operator.Equals, usuario.IdPersona.Value)
                    .Get();

                persona = personaResp.Models.FirstOrDefault();
            }

            // 3) Armamos apellidos
            var apellidos = string.Join(" ",
                new[] { persona?.PrimerApellido, persona?.SegundoApellido }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));

            // 4) Devolvemos el DTO con ESTADO incluido
            return new PerfilDto
            {
                NombreUsuario = usuario.NombreUsuario ?? "",
                Correo = usuario.CorreoElectronico ?? "",
                Nombres = persona?.Nombres ?? "",
                Apellidos = apellidos,
                CI = persona?.Ci ?? "",
                Rol = usuario.Rol,
                Estado = usuario.Estado   // <- aquí ya llega con el valor 1, 0, etc.
            };
        }

        public async Task<long> InsertarUsuarioAsync(UsuarioRow row)
        {
            var resp = await ClientOrThrow()
                .From<UsuarioRow>()
                .Insert(row, new Pg.QueryOptions());

            var created = resp.Models?.FirstOrDefault()
                          ?? throw new Exception("No se pudo insertar el usuario.");
            return created.IdUsuario;
        }

        public async Task<List<ReservaFullDto>> ObtenerReservasConTuristasAsync()
        {
            var client = ClientOrThrow();

            var resResp = await client
                .From<ReservaRow>()
                .Select("idReserva,contacto,nota,total,hotel,estado,fechaInicio,fechaFin,idUsuario")
                .Order("fechaInicio", Pg.Constants.Ordering.Descending)
                .Get();

            var reservas = resResp.Models?.ToList() ?? new List<ReservaRow>();
            if (reservas.Count == 0) return new List<ReservaFullDto>();

            var idsReservaObj = reservas.Select(r => (object)r.IdReserva).Distinct().ToList();

            var turistas = new List<TuristaRow>();
            if (idsReservaObj.Count > 0)
            {
                var turResp = await client
                    .From<TuristaRow>()
                    .Select("idTurista,idReserva,idPersona,nacionalidad,documentoIdentidad,restriccionAlimento")
                    .Filter("idReserva", Pg.Constants.Operator.In, idsReservaObj)
                    .Get();

                turistas = turResp.Models?.ToList() ?? new List<TuristaRow>();
            }

            var idsPersonasTuristaObj = turistas.Where(t => t.IdPersona.HasValue)
                                                .Select(t => (object)t.IdPersona!.Value)
                                                .Distinct()
                                                .ToList();

            var personasTuristaDict = new Dictionary<long, PersonaRow>();
            if (idsPersonasTuristaObj.Count > 0)
            {
                var perResp = await client
                    .From<PersonaRow>()
                    .Select("idPersona,nombres,primerApellido,segundoApellido")
                    .Filter("idPersona", Pg.Constants.Operator.In, idsPersonasTuristaObj)
                    .Get();

                var personas = perResp.Models?.ToList() ?? new List<PersonaRow>();
                personasTuristaDict = personas.ToDictionary(p => p.IdPersona, p => p);
            }

            var idsUsuariosObj = reservas.Where(r => r.IdUsuario.HasValue)
                                         .Select(r => (object)r.IdUsuario!.Value)
                                         .Distinct()
                                         .ToList();

            var usuarios = new List<UsuarioRow>();
            if (idsUsuariosObj.Count > 0)
            {
                var usrResp = await client
                    .From<UsuarioRow>()
                    .Select("idUsuario,idPersona")
                    .Filter("idUsuario", Pg.Constants.Operator.In, idsUsuariosObj)
                    .Get();

                usuarios = usrResp.Models?.ToList() ?? new List<UsuarioRow>();
            }

            var idsPersonasUsuarioObj = usuarios.Where(u => u.IdPersona.HasValue)
                                                .Select(u => (object)u.IdPersona!.Value)
                                                .Distinct()
                                                .ToList();

            var personasUsuarioDict = new Dictionary<long, PersonaRow>();
            if (idsPersonasUsuarioObj.Count > 0)
            {
                var perUsrResp = await client
                    .From<PersonaRow>()
                    .Select("idPersona,nombres,primerApellido,segundoApellido")
                    .Filter("idPersona", Pg.Constants.Operator.In, idsPersonasUsuarioObj)
                    .Get();

                var persUsr = perUsrResp.Models?.ToList() ?? new List<PersonaRow>();
                personasUsuarioDict = persUsr.ToDictionary(p => p.IdPersona, p => p);
            }

            var encargadoPorUsuarioId = usuarios.ToDictionary(
                u => u.IdUsuario,
                u =>
                {
                    if (u.IdPersona.HasValue &&
                        personasUsuarioDict.TryGetValue(u.IdPersona.Value, out var p))
                    {
                        var nom = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();
                        return string.Join(" ", nom.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                    }
                    return string.Empty;
                });

            var resultado = reservas.Select(r =>
            {
                var nombresTuristas = turistas.Where(t => t.IdReserva == r.IdReserva)
                                              .Select(t =>
                                              {
                                                  if (t.IdPersona.HasValue &&
                                                      personasTuristaDict.TryGetValue(t.IdPersona.Value, out var p))
                                                  {
                                                      var n = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();
                                                      return string.Join(" ", n.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                                                  }
                                                  return string.Empty;
                                              })
                                              .Where(s => !string.IsNullOrWhiteSpace(s))
                                              .ToList();

                var encargado = (r.IdUsuario.HasValue &&
                                 encargadoPorUsuarioId.TryGetValue(r.IdUsuario.Value, out var enc))
                                ? enc
                                : string.Empty;

                var dto = new ReservaFullDto
                {
                    IdReserva = r.IdReserva,
                    Contacto = r.Contacto,
                    Nota = r.Nota,
                    Total = r.Total,
                    Hotel = r.Hotel,
                    Estado = r.Estado,
                    FechaInicio = r.FechaInicio,
                    FechaFin = r.FechaFin,
                    IdUsuario = r.IdUsuario,
                    EncargadoNombre = encargado
                };

                foreach (var nt in nombresTuristas)
                    dto.Turistas.Add(nt);

                return dto;
            }).ToList();

            return resultado;
        }

        public async Task<long> InsertarReservaAsync(ReservaRow row)
        {
            var response = await ClientOrThrow()
                .From<ReservaRow>()
                .Insert(row, new Pg.QueryOptions()); // sin Returning

            var created = response.Models?.FirstOrDefault()
                          ?? throw new Exception("No se pudo insertar la reserva.");
            return created.IdReserva;
        }

        public async Task<long> InsertarPersonaAsync(PersonaRow row)
        {
            var resp = await ClientOrThrow()
                .From<PersonaRow>()
                .Insert(row, new Pg.QueryOptions());

            var created = resp.Models?.FirstOrDefault()
                          ?? throw new Exception("No se pudo insertar la persona.");
            return created.IdPersona;
        }

        // Inserta un turista garantizando que NO se envíe la PK y devolviendo el id generado.
        public async Task<long> InsertarTuristaAsync(TuristaRow row)
        {
            var client = ClientOrThrow();

            if (!row.IdReserva.HasValue || !row.IdPersona.HasValue)
                throw new Exception("InsertarTuristaAsync: faltan IdReserva/IdPersona.");

            var insert = new TuristaInsert
            {
                IdReserva = row.IdReserva.Value,
                IdPersona = row.IdPersona.Value,
                Nacionalidad = row.Nacionalidad,
                DocumentoIdentidad = row.DocumentoIdentidad,
                RestriccionAlimento = row.RestriccionAlimento
            };

            // Insert SIN la PK (imposible que se envíe idTurista:null)
            await client.From<TuristaInsert>().Insert(new List<TuristaInsert> { insert });

            // Resolver el id por la clave única (idReserva,idPersona)
            var sel = await client
                .From<TuristaRow>()
                .Select("idTurista,idReserva,idPersona")
                .Filter("idReserva", Pg.Constants.Operator.Equals, insert.IdReserva)
                .Filter("idPersona", Pg.Constants.Operator.Equals, insert.IdPersona)
                .Order("idTurista", Pg.Constants.Ordering.Descending)
                .Limit(1)
                .Get();

            var created = sel.Models?.FirstOrDefault()
                          ?? throw new Exception("No se pudo resolver idTurista tras el insert.");

            if (!created.IdTurista.HasValue || created.IdTurista.Value <= 0)
                throw new Exception("El registro insertado no devolvió un idTurista válido.");

            return created.IdTurista.Value;
        }





        public async Task<ReservaRow?> ObtenerReservaPorIdAsync(long idReserva)
        {
            var resp = await ClientOrThrow()
                .From<ReservaRow>()
                .Select("*")
                .Filter("idReserva", Pg.Constants.Operator.Equals, idReserva)
                .Get();

            return resp.Models.FirstOrDefault();
        }

        public async Task BorrarReservaPorRpcAsync(long idReserva)
        {
            var client = ClientOrThrow();

            await client.Rpc("rpc_borrar_reserva", new Dictionary<string, object>
            {
                ["p_idreserva"] = idReserva
            });
        }

        // Genérico: cambiar a cualquier estado
        public async Task CambiarEstadoReservaPorRpcAsync(long idReserva, short nuevoEstado)
        {
            var client = ClientOrThrow();

            await client.Rpc("rpc_cambiar_estado_reserva", new Dictionary<string, object>
            {
                ["p_idreserva"] = idReserva,
                ["p_estado"] = nuevoEstado
            });
        }

        public async Task<ReservaConTuristasDto> ObtenerReservaConTuristasPorIdAsync(long idReserva)
        {
            var client = ClientOrThrow();

            var resResp = await client
                .From<ReservaRow>()
                .Select("*")
                .Filter("idReserva", Pg.Constants.Operator.Equals, idReserva)
                .Get();

            var r = resResp.Models?.FirstOrDefault()
                    ?? throw new Exception("Reserva no encontrada.");

            var turResp = await client
                .From<TuristaRow>()
                .Select("idTurista,idReserva,idPersona,nacionalidad,documentoIdentidad,restriccionAlimento")
                .Filter("idReserva", Pg.Constants.Operator.Equals, idReserva)
                .Get();

            var turRows = turResp.Models ?? new List<TuristaRow>();

            // Personas
            var idsPer = turRows
                .Where(t => t.IdPersona.HasValue)
                .Select(t => (object)t.IdPersona!.Value)
                .Distinct()
                .ToList();

            var perDict = new Dictionary<long, PersonaRow>();
            if (idsPer.Count > 0)
            {
                var perResp = await client
                    .From<PersonaRow>()
                    .Select("idPersona,nombres,primerApellido,segundoApellido,ci")
                    .Filter("idPersona", Pg.Constants.Operator.In, idsPer)
                    .Get();

                foreach (var p in (perResp.Models ?? new List<PersonaRow>()))
                    perDict[p.IdPersona] = p;
            }

            var dto = new ReservaConTuristasDto
            {
                IdReserva = r.IdReserva,
                // Compat
                Plan = r.Contacto,
                Notas = r.Nota,
                MontoTotal = (decimal)(r.Total ?? 0m),
                Fecha = r.FechaInicio,
                // Reales
                Contacto = r.Contacto,
                Nota = r.Nota,
                Total = r.Total,
                Hotel = r.Hotel,
                FechaInicio = r.FechaInicio,
                FechaFin = r.FechaFin
            };

            foreach (var t in turRows)
            {
                var ti = new TuristaItemDto
                {
                    IdTurista = t.IdTurista.GetValueOrDefault(), // evita CS0266
                    IdPersona = t.IdPersona,                     // deja long? si tu DTO lo permite
                    Nacionalidad = t.Nacionalidad,
                    DocumentoIdentidad = t.DocumentoIdentidad,
                    RestriccionAlimento = t.RestriccionAlimento
                };

                if (t.IdPersona.HasValue && perDict.TryGetValue(t.IdPersona.Value, out var p))
                {
                    ti.Nombres = p.Nombres;
                    ti.PrimerApellido = p.PrimerApellido;
                    ti.SegundoApellido = p.SegundoApellido;
                    ti.CI = p.Ci;
                    ti.NombreCompleto = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();
                }

                dto.Turistas.Add(ti);
            }

            return dto;
        }



        public async Task<(long idPersona, long idUsuario)> CrearUsuarioYPersonaPorRpcAsync(
            string nombres,
            string primerApellido,
            string? segundoApellido,
            string? ci,
            string nombreUsuario,
            string correo,
            string hashBCrypt,
            string rol)
        {
            var client = ClientOrThrow();

            var payload = new Dictionary<string, object>
            {
                ["p_nombres"] = nombres,
                ["p_primerapellido"] = primerApellido,
                ["p_segundoapellido"] = segundoApellido,
                ["p_ci"] = ci,
                ["p_nombreusuario"] = nombreUsuario,
                ["p_correo"] = correo,
                ["p_hash"] = hashBCrypt,
                ["p_rol"] = rol
            };

            var rpc = await client.Rpc("rpc_crear_usuario_y_persona", payload);
            var txt = rpc.Content ?? "[]";

            using var doc = System.Text.Json.JsonDocument.Parse(txt);
            var root = doc.RootElement;
            if (root.ValueKind == System.Text.Json.JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                var row = root[0];
                long idPersona = row.GetProperty("idpersona").GetInt64();
                long idUsuario = row.GetProperty("idusuario").GetInt64();
                return (idPersona, idUsuario);
            }

            throw new Exception("RPC no devolvió ids.");
        }

        public async Task<bool> ActualizarReservaAsync(ReservaUpdate u)
        {
            var client = ClientOrThrow();

            var curResp = await client.From<ReservaRow>()
                .Select("*")
                .Filter("idReserva", Pg.Constants.Operator.Equals, u.IdReserva)
                .Get();

            var row = curResp.Models?.FirstOrDefault()
                      ?? throw new Exception("Reserva no encontrada.");

            // Preferimos campos reales si vienen:
            if (!string.IsNullOrWhiteSpace(u.Contacto)) row.Contacto = u.Contacto!.Trim();
            if (u.Total.HasValue) row.Total = u.Total.Value;
            if (u.Nota != null) row.Nota = u.Nota;
            if (!string.IsNullOrWhiteSpace(u.Hotel)) row.Hotel = u.Hotel!.Trim();
            if (u.FechaInicio.HasValue) row.FechaInicio = u.FechaInicio;
            if (u.FechaFin.HasValue) row.FechaFin = u.FechaFin;

            // Compat anterior (si aún llegan estos):
            if (!string.IsNullOrWhiteSpace(u.Plan)) row.Contacto = u.Plan!.Trim();
            if (u.MontoTotal.HasValue) row.Total = u.MontoTotal.Value;
            if (u.Notas != null) row.Nota = u.Notas;
            if (u.Fecha.HasValue) row.FechaInicio = u.Fecha;

            var upd = await client.From<ReservaRow>().Update(row);
            return upd is not null;
        }

        public async Task<bool> ActualizarPasswordAsync(long userId, string hash)
        {
            var resp = await _client.Rpc("cambiar_password", new { _id = userId, _hash = hash });
            return resp?.ResponseMessage?.IsSuccessStatusCode == true;
        }
        public async Task<string?> ActualizarDocumentoReservaAsync(long idReserva)
        {
            // 1) Cargar datos actuales
            var r = await _client
                .From<Reserva>()
                .Filter("idReserva", Supabase.Postgrest.Constants.Operator.Equals, idReserva)
                .Single() ?? throw new InvalidOperationException($"No existe la reserva {idReserva}");

            // Encargado (nombre del usuario dueño de la reserva)
            string encargadoNombre = "";
            if (r.IdUsuario > 0)
            {
                var u = (await _client.From<UsuarioRow>()
                                 .Select("idUsuario,idPersona")
                                 .Filter("idUsuario", Supabase.Postgrest.Constants.Operator.Equals, r.IdUsuario)
                                 .Get()).Models.FirstOrDefault();

                if (u?.IdPersona is long pid && pid > 0)
                {
                    var p = (await _client.From<PersonaRow>()
                                     .Select("idPersona,nombres,primerApellido,segundoApellido")
                                     .Filter("idPersona", Supabase.Postgrest.Constants.Operator.Equals, pid)
                                     .Get()).Models.FirstOrDefault();

                    if (p != null)
                        encargadoNombre = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();
                }
            }

            // Turistas + personas
            var tRows = (await _client.From<TuristaRow>()
                            .Select("idTurista,idReserva,idPersona,nacionalidad,documentoIdentidad,restriccionAlimento")
                            .Filter("idReserva", Supabase.Postgrest.Constants.Operator.Equals, idReserva)
                            .Get()).Models ?? new List<TuristaRow>();

            var idsPer = tRows.Where(t => t.IdPersona.HasValue)
                              .Select(t => (object)t.IdPersona!.Value)
                              .Distinct()
                              .ToArray();

            var perDict = new Dictionary<long, PersonaRow>();
            if (idsPer.Length > 0)
            {
                var pers = (await _client.From<PersonaRow>()
                                         .Select("idPersona,nombres,primerApellido,segundoApellido,ci")
                                         .Filter("idPersona", Supabase.Postgrest.Constants.Operator.In, idsPer)
                                         .Get()).Models ?? new List<PersonaRow>();
                foreach (var p in pers) perDict[p.IdPersona] = p;
            }

            // 2) Resolver archivo existente en Drive
            var fileId = ExtractDriveFileIdRobusto(r.DocumentoURL);
            if (string.IsNullOrWhiteSpace(fileId))
            {
                // No hay archivo previo: genera uno nuevo como siempre
                return await GenerarDocumentoReservaAsync(
                    idReserva,
                    detallePlan: r.Contacto ?? "",
                    noIncluye: "",
                    recomendaciones: r.Nota ?? "",
                    itinerarioPlano: ""
                );
            }

            var drive = await GoogleDriveOAuthHelper.BuildServiceAsync(_oauthClientSecretPath);

            // 3) Descargar a un .docx temporal para editarlo IN-PLACE (no tocamos bloques de texto libre)
            var tmpDir = Path.Combine(Path.GetTempPath(), "extremo_docs_edit");
            Directory.CreateDirectory(tmpDir);
            var localPath = Path.Combine(tmpDir, $"Voucher_{idReserva}_EDIT_{DateTime.Now:yyyyMMdd_HHmmss}.docx");
            using (var fs = new FileStream(localPath, FileMode.Create, FileAccess.Write))
            {
                await drive.Files.Get(fileId).DownloadAsync(fs);
            }

            // 4) Editar SOLO tokens de cabecera y la tabla de turistas (los demás bloques se dejan tal cual)
            using (var doc = WordprocessingDocument.Open(localPath, true))
            {
                var main = doc.MainDocumentPart!;
                var (contactoNombre, contactoMedio) = SplitContacto(r.Contacto);

                // Reemplazo seguro en cabecera (si el texto literal sigue presente).
                // Si ya no están los tokens, esto no afecta nada (preserva el contenido del usuario).
                ReplaceTokensAcrossRuns(main, new Dictionary<string, string>
                {
                    ["{{CONTACTO_NOMBRE}}"] = string.IsNullOrWhiteSpace(contactoNombre) ? "        " : contactoNombre + "   ",
                    ["{{CONTACTO_MEDIO}}"] = contactoMedio ?? "",
                    ["{{HOTEL}}"] = string.IsNullOrWhiteSpace(r.Hotel) ? "Sin hotel" : r.Hotel!,
                    ["{{ENCARGADO}}"] = encargadoNombre,
                    ["{{NOTA}}"] = r.Nota ?? "",
                    ["{{TOTAL}}"] = r.Total.ToString("0.00"),
                    ["{{FECHA_INICIO}}"] = r.FechaInicio.ToString("yyyy-MM-dd"),
                    ["{{FECHA_FIN}}"] = r.FechaFin.ToString("yyyy-MM-dd"),
                    ["{{RESERVA_ID}}"] = r.IdReserva.ToString()
                });

                // Reconstruir filas de turistas (preservando encabezado y pie).
                var filasTuristas = new List<string[]>();
                int idx = 1;
                foreach (var t in tRows)
                {
                    string nombre = "";
                    if (t.IdPersona.HasValue && perDict.TryGetValue(t.IdPersona.Value, out var p))
                        nombre = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();

                    filasTuristas.Add(new[]
                    {
                idx.ToString(),
                nombre,
                t.DocumentoIdentidad ?? "",
                t.Nacionalidad ?? "",
                t.RestriccionAlimento ?? ""
            });
                    idx++;
                }

                ReplaceTouristTableDataPreservingFooter(main, "BM_TURISTAS", filasTuristas);

                // Limpieza por si Word dejó párrafos vacíos
                TrimTrailingEmptyParagraphs(main);
                NormalizeNoBlankPages(main);
                main.Document.Save();
            }

            // 5) Subir como UPDATE sobre el MISMO archivo (conserva URL)
            using (var fsUp = new FileStream(localPath, FileMode.Open, FileAccess.Read))
            {
                var meta = new Google.Apis.Drive.v3.Data.File { Name = $"Reserva_{idReserva}.docx" };
                var update = drive.Files.Update(meta, fileId, fsUp, "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
                update.Fields = "id, webViewLink, webContentLink";
                var result = await update.UploadAsync();
                if (result.Exception != null) throw result.Exception;
                var updated = update.ResponseBody;
                return updated.WebViewLink ?? updated.WebContentLink ?? r.DocumentoURL;
            }
        }

        // =================== NUEVO helper: reemplaza TODAS las filas de datos entre la fila del bookmark y el footer ===================
        private static void ReplaceTouristTableDataPreservingFooter(
            MainDocumentPart main, string bookmarkName, List<string[]> dataRows)
        {
            var bmStart = main.Document.Body
                .Descendants<DocumentFormat.OpenXml.Wordprocessing.BookmarkStart>()
                .FirstOrDefault(b => b.Name?.Value == bookmarkName);
            if (bmStart == null) return;

            var table = bmStart.Ancestors<DocumentFormat.OpenXml.Wordprocessing.Table>().FirstOrDefault();
            var rowWithBookmark = bmStart.Ancestors<DocumentFormat.OpenXml.Wordprocessing.TableRow>().FirstOrDefault();
            if (table == null || rowWithBookmark == null) return;

            // Ubicar footer (primera celda "Fecha Inicio")
            var footerRow = table.Elements<DocumentFormat.OpenXml.Wordprocessing.TableRow>()
                                 .FirstOrDefault(tr =>
                                 {
                                     var firstCellText = tr.Elements<DocumentFormat.OpenXml.Wordprocessing.TableCell>()
                                                           .FirstOrDefault()?
                                                           .InnerText?
                                                           .Trim() ?? "";
                                     return firstCellText.Equals("Fecha Inicio", StringComparison.OrdinalIgnoreCase);
                                 });

            // 1) Borrar filas de datos existentes (entre rowWithBookmark y footer)
            var rows = table.Elements<DocumentFormat.OpenXml.Wordprocessing.TableRow>().ToList();
            int idxBookmark = rows.IndexOf(rowWithBookmark);
            int idxFooter = footerRow != null ? rows.IndexOf(footerRow) : -1;

            if (idxBookmark >= 0)
            {
                // rango de datos existentes
                int start = idxBookmark;
                int end = (idxFooter > idxBookmark) ? idxFooter - 1 : rows.Count - 1;

                // elimina TODAS las filas de datos actuales (para reinsertar limpias)
                for (int i = end; i >= start; i--)
                {
                    rows[i].Remove();
                }
            }

            // 2) Insertar las nuevas filas de datos (clon + fill) antes del footer (si hay) o al final
            if (dataRows.Count == 0) return;

            // Usamos la antigua "rowWithBookmark" como plantilla de formato
            var template = (DocumentFormat.OpenXml.Wordprocessing.TableRow)rowWithBookmark.CloneNode(true);

            // Inserta en orden
            foreach (var data in dataRows)
            {
                var clone = (DocumentFormat.OpenXml.Wordprocessing.TableRow)template.CloneNode(true);
                FillRowTexts(clone, data);

                if (footerRow != null)
                    table.InsertBefore(clone, footerRow);
                else
                    table.AppendChild(clone);
            }
        }

        // =================== NUEVO helper: extrae id de Google Drive desde distintas formas de URL ===================
        private static string? ExtractDriveFileIdRobusto(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            var u = url.Trim();
            // formatos típicos
            // https://drive.google.com/file/d/{ID}/view?usp=...
            var idx = u.IndexOf("/file/d/", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                var s = u.Substring(idx + 8);
                var end = s.IndexOf('/', 1);
                return end > 0 ? s.Substring(1, end - 1) : s;
            }
            // https://drive.google.com/open?id={ID}
            var q = System.Web.HttpUtility.ParseQueryString(new Uri(u).Query);
            var id = q.Get("id");
            if (!string.IsNullOrWhiteSpace(id)) return id;

            // pega ID directamente
            if (u.Length >= 25 && !u.Contains("http", StringComparison.OrdinalIgnoreCase))
                return u;

            return null;
        }
        private static List<string> TryReadListUnderHeading(MainDocumentPart main, string heading)
        {
            var res = new List<string>();
            if (main?.Document?.Body == null) return res;

            foreach (var tr in main.Document.Body.Descendants<DocumentFormat.OpenXml.Wordprocessing.TableRow>())
            {
                var tds = tr.Elements<DocumentFormat.OpenXml.Wordprocessing.TableCell>().ToList();
                if (tds.Count < 2) continue;

                var label = tds[0].InnerText?.Trim() ?? "";
                if (!label.Equals(heading, StringComparison.OrdinalIgnoreCase)) continue;

                // contenido (segunda celda), normaliza bullets "• "
                var txt = tds[1].InnerText ?? "";
                var parts = txt.Replace("\r\n", "\n").Split('\n');
                foreach (var p in parts)
                {
                    var s = (p ?? "").Trim();
                    if (string.IsNullOrWhiteSpace(s)) continue;
                    if (!s.StartsWith("•")) s = "• " + s;
                    res.Add(s);
                }
                break;
            }
            return res;
        }

        // Extrae el itinerario existente como texto plano (DÍA n + cuerpo) leyendo
        // las “tarjetas” (tablas 1x1) insertadas después del bookmark BM_ITINERARIO.
        private static string TryReadItineraryAfterBookmark(MainDocumentPart main, string bmName, string stopAtBookmark = "BM_UBICACION")
        {
            if (main?.Document?.Body == null) return "";
            var body = main.Document.Body;

            var start = body.Descendants<DocumentFormat.OpenXml.Wordprocessing.BookmarkStart>()
                            .FirstOrDefault(b => b.Name?.Value == bmName);
            if (start == null) return "";

            var stop = body.Descendants<DocumentFormat.OpenXml.Wordprocessing.BookmarkStart>()
                           .FirstOrDefault(b => b.Name?.Value == stopAtBookmark);

            var items = new List<(string title, string body)>();

            // Recorre tablas (tarjetas) entre ambos bookmarks
            OpenXmlElement cur = start.Parent ?? body;
            for (var node = cur.NextSibling(); node != null && node != stop?.Parent; node = node.NextSibling())
            {
                if (node is DocumentFormat.OpenXml.Wordprocessing.Table tbl)
                {
                    var cell = tbl.Descendants<DocumentFormat.OpenXml.Wordprocessing.TableCell>().FirstOrDefault();
                    if (cell != null)
                    {
                        var paras = cell.Elements<DocumentFormat.OpenXml.Wordprocessing.Paragraph>().ToList();
                        if (paras.Count >= 1)
                        {
                            var title = paras[0].InnerText?.Trim() ?? "";
                            var bodyTxt = (paras.Count >= 2 ? paras[1].InnerText : "").Trim();
                            if (!string.IsNullOrWhiteSpace(title))
                                items.Add((title, bodyTxt));
                        }
                    }
                }
            }

            if (items.Count == 0) return "";
            // Devuelve texto plano estilo:
            // DÍA 1\nlinea...\n\nDÍA 2\nlinea...
            var sb = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) sb.AppendLine().AppendLine();
                sb.AppendLine(items[i].title);
                if (!string.IsNullOrWhiteSpace(items[i].body))
                    sb.Append(items[i].body);
            }
            return sb.ToString();
        }
        private static async Task<string?> DownloadDriveFileAsync(Google.Apis.Drive.v3.DriveService drive, string fileId)
        {
            try
            {
                var req = drive.Files.Get(fileId);
                var tmp = Path.Combine(Path.GetTempPath(), $"extremo_prev_{fileId}_{DateTime.Now:yyyyMMdd_HHmmss}.docx");
                await using var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write);
                await req.DownloadAsync(fs);
                return tmp;
            }
            catch { return null; }
        }


        public async Task<bool> ActualizarUsuarioYPersonaAsync(UserPersonaVM m)
        {
            // ===== Lectura PRE (para diagnosticar) =====
            var pBefore = (await _client.From<PersonaRow>()
                                        .Select("*")
                                        .Filter("idPersona", Operator.Equals, m.IdPersona)
                                        .Get()).Models.FirstOrDefault();

            var uBefore = (await _client.From<UsuarioRow>()
                                        .Select("*")
                                        .Filter("idUsuario", Operator.Equals, m.IdUsuario)
                                        .Get()).Models.FirstOrDefault();

            if (pBefore == null || uBefore == null)
                throw new Exception($"No se encontraron filas previas: persona={m.IdPersona}, usuario={m.IdUsuario}.");

            // ===== PATCH Persona =====
            var pUpd = await _client.From<PersonaRow>()
                .Filter("idPersona", Operator.Equals, m.IdPersona)
                .Set(p => p.Nombres, m.Nombres)
                .Set(p => p.PrimerApellido, m.PrimerApellido)
                .Set(p => p.SegundoApellido, m.SegundoApellido)
                .Set(p => p.Ci, m.Ci)
                .Update();

            if (pUpd?.ResponseMessage?.IsSuccessStatusCode != true)
            {
                var body = await pUpd!.ResponseMessage!.Content.ReadAsStringAsync();
                throw new Exception($"PATCH persona {(int)pUpd.ResponseMessage.StatusCode}: {body}");
            }

            // ===== PATCH Usuario (NO contraseña, NO estado) =====
            var uUpd = await _client.From<UsuarioRow>()
                .Filter("idUsuario", Operator.Equals, m.IdUsuario)
                .Set(u => u.IdPersona, m.IdPersona)
                .Set(u => u.NombreUsuario, m.NombreUsuario)
                .Set(u => u.CorreoElectronico, m.CorreoElectronico)
                .Set(u => u.Rol, m.Rol) // "Administrador" | "Trabajador"
                .Set(u => u.FechaActualizacion, DateTimeOffset.UtcNow)
                .Update();

            if (uUpd?.ResponseMessage?.IsSuccessStatusCode != true)
            {
                var body = await uUpd!.ResponseMessage!.Content.ReadAsStringAsync();
                throw new Exception($"PATCH usuario {(int)uUpd.ResponseMessage.StatusCode}: {body}");
            }

            // ===== Lectura POST (verificación real) =====
            var pAfter = (await _client.From<PersonaRow>()
                                       .Select("*")
                                       .Filter("idPersona", Operator.Equals, m.IdPersona)
                                       .Get()).Models.FirstOrDefault();

            var uAfter = (await _client.From<UsuarioRow>()
                                       .Select("*")
                                       .Filter("idUsuario", Operator.Equals, m.IdUsuario)
                                       .Get()).Models.FirstOrDefault();

            if (pAfter == null || uAfter == null)
                throw new Exception("Post-lectura falló: no se encontraron filas después del update.");

            bool personaCambio =
                (pBefore.Nombres ?? "") != (pAfter.Nombres ?? "") ||
                (pBefore.PrimerApellido ?? "") != (pAfter.PrimerApellido ?? "") ||
                (pBefore.SegundoApellido ?? "") != (pAfter.SegundoApellido ?? "") ||
                (pBefore.Ci ?? "") != (pAfter.Ci ?? "");

            bool usuarioCambio =
                (uBefore.NombreUsuario ?? "") != (uAfter.NombreUsuario ?? "") ||
                (uBefore.CorreoElectronico ?? "") != (uAfter.CorreoElectronico ?? "") ||
                (uBefore.Rol ?? "") != (uAfter.Rol ?? "");

            if (!(personaCambio || usuarioCambio))
            {
                // Nada cambió: arma mensaje con detalles para ver el “por qué”
                string detalle =
                    $"Persona antes/dep:\n" +
                    $"- Nombres:        '{pBefore.Nombres}' -> '{pAfter.Nombres}'\n" +
                    $"- PrimerApellido:  '{pBefore.PrimerApellido}' -> '{pAfter.PrimerApellido}'\n" +
                    $"- SegundoApellido: '{pBefore.SegundoApellido}' -> '{pAfter.SegundoApellido}'\n" +
                    $"- CI:              '{pBefore.Ci}' -> '{pAfter.Ci}'\n\n" +
                    $"Usuario antes/dep:\n" +
                    $"- NombreUsuario:   '{uBefore.NombreUsuario}' -> '{uAfter.NombreUsuario}'\n" +
                    $"- Correo:          '{uBefore.CorreoElectronico}' -> '{uAfter.CorreoElectronico}'\n" +
                    $"- Rol:             '{uBefore.Rol}' -> '{uAfter.Rol}'\n";

                throw new Exception("El servidor respondió OK, pero los valores no cambiaron.\n" +
                                    "Posibles causas: RLS/policies que permiten SELECT pero bloquean UPDATE, " +
                                    "o el filtro no coincide con la fila.\n\n" + detalle);
            }

            return true;
        }
        public Task<bool> ReemplazarTuristasDeReservaAsync(
    long idReserva,
    List<TuristaUpdate> turistas,
    IEnumerable<long> idsEliminar)
    => ReemplazarTuristasDeReservaCore(
        idReserva,
        turistas ?? new List<TuristaUpdate>(),
        borrarNoCoincidentes: false,
        idsEliminar: idsEliminar ?? Enumerable.Empty<long>());
        private async Task<bool> ReemplazarTuristasDeReservaCore(
      long idReserva,
      List<TuristaUpdate> turistas,
      bool borrarNoCoincidentes,
      IEnumerable<long> idsEliminar)
        {
            var client = ClientOrThrow();

            // 1) Traer lista actual de turistas de la reserva
            var actualesResp = await client.From<TuristaRow>()
                .Select("idTurista,idReserva,idPersona,nacionalidad,documentoIdentidad,restriccionAlimento")
                .Filter("idReserva", Pg.Constants.Operator.Equals, idReserva)
                .Get();

            var actuales = actualesResp.Models?.ToList() ?? new List<TuristaRow>();

            // Índices para emparejar por distintas llaves (idTurista, idPersona, documento)
            var byId = actuales.Where(a => a.IdTurista.HasValue)
                               .ToDictionary(a => a.IdTurista!.Value, a => a);

            var byPersona = actuales.Where(a => a.IdPersona.HasValue)
                                    .GroupBy(a => a.IdPersona!.Value)
                                    .ToDictionary(g => g.Key, g => g.First());

            var byDoc = actuales.Where(a => !string.IsNullOrWhiteSpace(a.DocumentoIdentidad))
                                .GroupBy(a => a.DocumentoIdentidad!.Trim().ToLowerInvariant())
                                .ToDictionary(g => g.Key, g => g.First());

            // Sets de “vistos” para decidir qué conservar al final (si se usa borrarNoCoincidentes)
            var vistosIdTurista = new HashSet<long>();
            var vistosIdPersona = new HashSet<long>();
            var vistosDocumento = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            turistas ??= new List<TuristaUpdate>();

            // 2) UPSERT por cada turista entrante (update si existe, insert si no)
            foreach (var t in turistas.Where(x => !string.IsNullOrWhiteSpace(x.Nombres)))
            {
                // Resolver o crear PERSONA
                var idPersona = await ResolverOCrearPersonaAsync(client, t);

                // Normalizar documento
                string docNorm = (string.IsNullOrWhiteSpace(t.DocumentoIdentidad) ? t.CI : t.DocumentoIdentidad)?.Trim() ?? "";
                string docKey = docNorm.ToLowerInvariant();

                // Intentar emparejar contra existentes
                TuristaRow? row = null;

                if (t.IdTurista.HasValue && byId.TryGetValue(t.IdTurista.Value, out var rById))
                    row = rById;
                else if (byPersona.TryGetValue(idPersona, out var rByPer))
                    row = rByPer;
                else if (!string.IsNullOrEmpty(docNorm) && byDoc.TryGetValue(docKey, out var rByDoc))
                    row = rByDoc;

                if (row != null)
                {
                    // UPDATE
                    row.IdPersona = idPersona;
                    if (!string.IsNullOrWhiteSpace(t.Nacionalidad)) row.Nacionalidad = t.Nacionalidad;
                    if (!string.IsNullOrWhiteSpace(docNorm)) row.DocumentoIdentidad = docNorm;
                    if (t.RestriccionAlimento != null) row.RestriccionAlimento = t.RestriccionAlimento;

                    await client.From<TuristaRow>().Update(row);

                    if (row.IdTurista.HasValue) vistosIdTurista.Add(row.IdTurista.Value);
                    if (row.IdPersona.HasValue) vistosIdPersona.Add(row.IdPersona.Value);
                    if (!string.IsNullOrEmpty(row.DocumentoIdentidad)) vistosDocumento.Add(row.DocumentoIdentidad);
                }
                else
                {
                    // INSERT (usando tipo sin PK)
                    var insert = new TuristaInsert
                    {
                        IdReserva = idReserva,
                        IdPersona = idPersona,
                        Nacionalidad = t.Nacionalidad,
                        DocumentoIdentidad = docNorm,
                        RestriccionAlimento = t.RestriccionAlimento
                    };

                    await client.From<TuristaInsert>().Insert(new List<TuristaInsert> { insert });

                    // Marcar “vistos” para la lógica opcional de borrado
                    vistosIdPersona.Add(idPersona);
                    if (!string.IsNullOrEmpty(docNorm)) vistosDocumento.Add(docNorm);
                }
            }

            // 3) Borrar explícitos (los que marcaste y envías desde la vista)
            if (idsEliminar != null)
            {
                foreach (var idTur in idsEliminar)
                {
                    await client.From<TuristaRow>()
                        .Filter("idTurista", Pg.Constants.Operator.Equals, idTur)
                        .Delete();
                }
            }

            // 4) Opcional: borrar los no coincidentes (modo “reemplazar duro”)
            if (borrarNoCoincidentes)
            {
                foreach (var a in actuales)
                {
                    bool keep =
                        (a.IdTurista.HasValue && vistosIdTurista.Contains(a.IdTurista.Value)) ||
                        (a.IdPersona.HasValue && vistosIdPersona.Contains(a.IdPersona.Value)) ||
                        (!string.IsNullOrWhiteSpace(a.DocumentoIdentidad) && vistosDocumento.Contains(a.DocumentoIdentidad!));

                    if (!keep && a.IdTurista.HasValue)
                    {
                        await client.From<TuristaRow>()
                            .Filter("idTurista", Pg.Constants.Operator.Equals, a.IdTurista.Value)
                            .Delete();
                    }
                }
            }

            return true;
        }


        // Helper: resuelve/crea Persona y devuelve su IdPersona
        private static async Task<long> ResolverOCrearPersonaAsync(SbClient client, TuristaUpdate t)
        {
            PersonaRow? persona = null;

            // 1) Buscar por IdPersona
            if (t.IdPersona.HasValue)
            {
                var pr = await client.From<PersonaRow>().Select("*")
                    .Filter("idPersona", Pg.Constants.Operator.Equals, t.IdPersona.Value)
                    .Get();
                persona = pr.Models?.FirstOrDefault();
            }

            // 2) Buscar por CI/Documento si no hubo match
            string? doc = string.IsNullOrWhiteSpace(t.DocumentoIdentidad) ? t.CI : t.DocumentoIdentidad;
            if (persona is null && !string.IsNullOrWhiteSpace(doc))
            {
                var pr = await client.From<PersonaRow>().Select("*")
                    .Filter("ci", Pg.Constants.Operator.Equals, doc.Trim())
                    .Get();
                persona = pr.Models?.FirstOrDefault();
            }

            if (persona is null)
            {
                // 3) Crear
                var nueva = new PersonaRow
                {
                    Nombres = t.Nombres ?? "",
                    PrimerApellido = t.PrimerApellido,
                    SegundoApellido = t.SegundoApellido,
                    Ci = doc
                };
                var ins = await client.From<PersonaRow>().Insert(nueva, new Pg.QueryOptions());
                var created = ins.Models?.FirstOrDefault()
                              ?? throw new Exception("No se pudo crear la persona.");
                return created.IdPersona;
            }
            else
            {
                // 4) Actualizar datos básicos si vinieron nuevos valores
                bool changed = false;

                if (!string.IsNullOrWhiteSpace(t.Nombres) && t.Nombres != persona.Nombres)
                {
                    persona.Nombres = t.Nombres;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(t.PrimerApellido) && t.PrimerApellido != persona.PrimerApellido)
                {
                    persona.PrimerApellido = t.PrimerApellido;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(t.SegundoApellido) && t.SegundoApellido != persona.SegundoApellido)
                {
                    persona.SegundoApellido = t.SegundoApellido;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(doc) && doc != persona.Ci)
                {
                    persona.Ci = doc;
                    changed = true;
                }

                if (changed)
                    await client.From<PersonaRow>().Update(persona);

                return persona.IdPersona;
            }
        }







        // =================== DOC/DRIVE (AUMENTOS: FECHA_INICIO/FIN y CONTACTO_NOMBRE/MEDIO) ===================

        // =================== REEMPLAZA COMPLETO ESTE MÉTODO ===================
        public async Task<string?> GenerarDocumentoReservaAsync(
      long idReserva,
      string detallePlan,
      string noIncluye,
      string recomendaciones,
      string itinerarioPlano)
        {
            // 0) Plantilla base
            string templatePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Docs", "VoucherTemplate.docx");
            if (!IOFile.Exists(templatePath))
                throw new FileNotFoundException("No se encontró la plantilla del voucher.", templatePath);

            // 1) Datos base
            var r = await _client
                .From<Reserva>()
                .Filter("idReserva", Supabase.Postgrest.Constants.Operator.Equals, idReserva)
                .Single() ?? throw new InvalidOperationException($"No existe la reserva {idReserva}");

            // Encargado (nombre del usuario dueño de la reserva)
            string encargadoNombre = "";
            if (r.IdUsuario > 0)
            {
                var u = (await _client.From<UsuarioRow>()
                                 .Select("idUsuario,idPersona")
                                 .Filter("idUsuario", Supabase.Postgrest.Constants.Operator.Equals, r.IdUsuario)
                                 .Get()).Models.FirstOrDefault();

                if (u?.IdPersona is long pid && pid > 0)
                {
                    var p = (await _client.From<PersonaRow>()
                                     .Select("idPersona,nombres,primerApellido,segundoApellido")
                                     .Filter("idPersona", Supabase.Postgrest.Constants.Operator.Equals, pid)
                                     .Get()).Models.FirstOrDefault();

                    if (p != null)
                        encargadoNombre = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();
                }
            }

            // Turistas + personas
            var tRows = (await _client.From<TuristaRow>()
                            .Select("idTurista,idReserva,idPersona,nacionalidad,documentoIdentidad,restriccionAlimento")
                            .Filter("idReserva", Supabase.Postgrest.Constants.Operator.Equals, idReserva)
                            .Get()).Models ?? new List<TuristaRow>();

            var idsPer = tRows.Where(t => t.IdPersona.HasValue)
                              .Select(t => (object)t.IdPersona!.Value)
                              .Distinct()
                              .ToArray();

            var perDict = new Dictionary<long, PersonaRow>();
            if (idsPer.Length > 0)
            {
                var pers = (await _client.From<PersonaRow>()
                                         .Select("idPersona,nombres,primerApellido,segundoApellido,ci")
                                         .Filter("idPersona", Supabase.Postgrest.Constants.Operator.In, idsPer)
                                         .Get()).Models ?? new List<PersonaRow>();
                foreach (var p in pers) perDict[p.IdPersona] = p;
            }

            // 2) Si ya hay documento en Drive, extrae contenido vigente para usarlo como "default"
            //    cuando los parámetros vienen vacíos. NO tocamos lo que el usuario ya escribió.
            string? existingFileId = ExtractDriveFileIdRobusto(r.DocumentoURL);
            string? prevDocPath = null;
            List<string> prevDetalle = null, prevNoIncluye = null, prevRecom = null;
            string prevItinerario = null;

            Google.Apis.Drive.v3.DriveService drive = await GoogleDriveOAuthHelper.BuildServiceAsync(_oauthClientSecretPath);

            if (!string.IsNullOrWhiteSpace(existingFileId))
            {
                prevDocPath = await DownloadDriveFileAsync(drive, existingFileId);
                if (!string.IsNullOrWhiteSpace(prevDocPath) && IOFile.Exists(prevDocPath))
                {
                    using var prev = WordprocessingDocument.Open(prevDocPath, false);
                    var mainPrev = prev.MainDocumentPart!;
                    prevDetalle = TryReadListUnderHeading(mainPrev, "Detalle del plan / servicio");
                    prevNoIncluye = TryReadListUnderHeading(mainPrev, "Servicios no incluidos");
                    prevRecom = TryReadListUnderHeading(mainPrev, "Recomendaciones");
                    prevItinerario = TryReadItineraryAfterBookmark(mainPrev, "BM_ITINERARIO", "BM_UBICACION");
                }
            }

            // 3) Normalizar textos: si me mandas vacío -> conservo lo que ya existe
            string detallePlanEff = string.IsNullOrWhiteSpace(detallePlan)
                ? string.Join("\n", (prevDetalle ?? new List<string> { " " }))
                : detallePlan.Trim();

            string noIncluyeEff = string.IsNullOrWhiteSpace(noIncluye)
                ? string.Join("\n", (prevNoIncluye ?? new List<string> { " " }))
                : noIncluye.Trim();

            string recomendacionesEff = string.IsNullOrWhiteSpace(recomendaciones)
                ? string.Join("\n", (prevRecom ?? new List<string> { r.Nota ?? " " }))
                : recomendaciones.Trim();

            string itinerarioEff = string.IsNullOrWhiteSpace(itinerarioPlano)
                ? (prevItinerario ?? " ")
                : itinerarioPlano.Trim();

            // 4) Preparar salida (siempre regeneramos desde plantilla para consistencia visual)
            var outDir = Path.Combine(Path.GetTempPath(), "extremo_docs");
            Directory.CreateDirectory(outDir);
            var outPath = Path.Combine(outDir, $"Voucher_{idReserva}_{DateTime.Now:yyyyMMdd_HHmmss}.docx");
            IOFile.Copy(templatePath, outPath, overwrite: true);

            // 5) Relleno desde cero con los valores efectivos (conservando los previos cuando no envías nuevos)
            using (var doc = WordprocessingDocument.Open(outPath, true))
            {
                var main = doc.MainDocumentPart!;
                var (contactoNombre, contactoMedio) = SplitContacto(r.Contacto);

                ReplaceTokensAcrossRuns(main, new Dictionary<string, string>
                {
                    ["{{CONTACTO_NOMBRE}}"] = string.IsNullOrWhiteSpace(contactoNombre) ? "        " : contactoNombre + "   ",
                    ["{{CONTACTO_MEDIO}}"] = contactoMedio ?? "",
                    ["{{HOTEL}}"] = string.IsNullOrWhiteSpace(r.Hotel) ? "Sin hotel" : r.Hotel!,
                    ["{{ENCARGADO}}"] = encargadoNombre,
                    ["{{NOTA}}"] = r.Nota ?? "",
                    ["{{TOTAL}}"] = r.Total.ToString("0.00"),
                    ["{{FECHA_INICIO}}"] = r.FechaInicio.ToString("yyyy-MM-dd"),
                    ["{{FECHA_FIN}}"] = r.FechaFin.ToString("yyyy-MM-dd"),
                    ["{{RESERVA_ID}}"] = r.IdReserva.ToString()
                });

                // Bloques multilínea (misma hoja)
                ReplaceTokenWithLinesAcrossRuns(main, "{{DETALLE_PLAN}}", SplitLines(detallePlanEff));
                ReplaceTokenWithLinesAcrossRuns(main, "{{NO_INCLUYE}}", SplitLines(noIncluyeEff));
                ReplaceTokenWithLinesAcrossRuns(main, "{{RECOMENDACIONES}}", SplitLines(recomendacionesEff));

                // Itinerario en su propia hoja
                InsertPageBreakBeforeBookmark(main, "BM_ITINERARIO");
                var cards = string.IsNullOrWhiteSpace(itinerarioEff) ? new List<(string title, string body)>() : BuildItineraryCards(itinerarioEff);
                if (cards.Count > 0) InsertItineraryCards(main, "BM_ITINERARIO", cards);

                // Tabla de turistas preservando pie
                var filasTuristas = new List<string[]>();
                int idx = 1;
                foreach (var t in tRows)
                {
                    string nombre = "";
                    if (t.IdPersona.HasValue && perDict.TryGetValue(t.IdPersona.Value, out var p))
                        nombre = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();

                    filasTuristas.Add(new[]
                    {
                idx.ToString(),
                nombre,
                t.DocumentoIdentidad ?? "",
                t.Nacionalidad ?? "",
                t.RestriccionAlimento ?? ""
            });
                    idx++;
                }
                if (filasTuristas.Count > 0)
                    FillTouristTablePreservingFooter(main, "BM_TURISTAS", filasTuristas);

                // Ubicación en su propia hoja (si la usas)
                InsertPageBreakBeforeBookmark(main, "BM_UBICACION");

                // Limpieza para no dejar hojas en blanco
                CollapseConsecutivePageBreaks(main);
                TrimTrailingEmptyParagraphs(main);

                main.Document.Save();
            }

            // 6) Subir a Drive: si hay archivo previo -> UPDATE; si no -> CREATE
            await using var fs = new FileStream(outPath, FileMode.Open, FileAccess.Read);

            if (string.IsNullOrWhiteSpace(existingFileId))
            {
                var meta = new GDriveFile
                {
                    Name = $"Reserva_{idReserva}.docx",
                    Parents = string.IsNullOrWhiteSpace(_driveFolderId) ? null : new[] { _driveFolderId }
                };
                var create = drive.Files.Create(meta, fs, "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
                create.Fields = "id, webViewLink, webContentLink";
                var result = await create.UploadAsync();
                if (result.Exception != null) throw result.Exception;

                var gfile = create.ResponseBody;
                var perm = new Google.Apis.Drive.v3.Data.Permission { Type = "anyone", Role = "reader" };
                await drive.Permissions.Create(perm, gfile.Id).ExecuteAsync();

                var url = gfile.WebViewLink ?? gfile.WebContentLink ?? $"https://drive.google.com/file/d/{gfile.Id}/view";
                await ActualizarReservaDocumentoUrlAsync(idReserva, url);
                return url;
            }
            else
            {
                fs.Position = 0;
                var meta = new GDriveFile { Name = $"Reserva_{idReserva}.docx" };
                var update = drive.Files.Update(meta, existingFileId, fs, "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
                update.Fields = "id, webViewLink, webContentLink";
                var result = await update.UploadAsync();
                if (result.Exception != null) throw result.Exception;

                var updated = update.ResponseBody;
                var url = updated.WebViewLink ?? updated.WebContentLink ?? r.DocumentoURL;
                if (string.IsNullOrWhiteSpace(r.DocumentoURL) || !string.Equals(r.DocumentoURL, url, StringComparison.OrdinalIgnoreCase))
                    await ActualizarReservaDocumentoUrlAsync(idReserva, url);

                return url;
            }
        }


        // ---------- Helpers de salto de página / limpieza ----------
        private static Paragraph NewPageBreakPara() =>
            new Paragraph(new Run(new Break() { Type = BreakValues.Page }));

        private static bool IsEmptyPara(OpenXmlElement? el) =>
            el is Paragraph p && !p.Descendants<Text>().Any(t => !string.IsNullOrWhiteSpace(t.Text));

        private static bool IsPageBreakPara(OpenXmlElement? el) =>
            el is Paragraph p && p.Descendants<Break>().Any(b => b.Type == BreakValues.Page);

        private static void StartNewPageAtBookmark(MainDocumentPart main, string bmName)
        {
            var body = main.Document.Body;
            var bm = body.Descendants<BookmarkStart>().FirstOrDefault(b => b.Name?.Value == bmName);
            if (bm == null) return;

            var anchor = bm.Ancestors<Paragraph>().FirstOrDefault() ?? body.Elements<Paragraph>().FirstOrDefault();
            if (anchor == null) return;

            // Evita doble page-break
            var prev = anchor.PreviousSibling();
            while (prev != null && IsEmptyPara(prev)) prev = prev.PreviousSibling();
            if (!IsPageBreakPara(prev))
                anchor.InsertBeforeSelf(NewPageBreakPara());
        }

        private static void CollapsePageBreaksAndEmpties(MainDocumentPart main)
        {
            var body = main.Document.Body;
            var cursor = body.FirstChild;
            OpenXmlElement? lastKept = null;

            while (cursor != null)
            {
                var next = cursor.NextSibling();

                if (IsEmptyPara(cursor))
                {
                    if (lastKept is Paragraph && IsEmptyPara(lastKept))
                    {
                        cursor.Remove();
                        cursor = next;
                        continue;
                    }
                }
                if (IsPageBreakPara(cursor) && (IsPageBreakPara(lastKept) || lastKept == null))
                {
                    cursor.Remove();
                    cursor = next;
                    continue;
                }

                lastKept = cursor;
                cursor = next;
            }

            // No termines en page-break (evita hoja en blanco al final)
            var tail = body.Elements().LastOrDefault();
            if (IsPageBreakPara(tail)) tail!.Remove();
        }

        static void InsertItineraryCards(MainDocumentPart main, string bookmarkName, List<(string title, string body)> cards)
        {
            if (main?.Document?.Body == null || string.IsNullOrWhiteSpace(bookmarkName) || cards == null || cards.Count == 0)
                return;

            var bmStart = main.Document.Body
                .Descendants<BookmarkStart>()
                .FirstOrDefault(b => b.Name?.Value == bookmarkName);

            if (bmStart == null) return;

            // Intentar obtener el mismo fill que usa "Recomendaciones"
            string fillHex = TryGetSectionShadingHex(main, "Recomendaciones") ?? "EEF2FF"; // fallback suave

            var anchor = bmStart.Parent ?? (OpenXmlElement)main.Document.Body;

            for (int i = 0; i < cards.Count; i++)
            {
                var (title, body) = cards[i];

                var cellProps = new TableCellProperties(
                    new TableCellWidth { Type = TableWidthUnitValues.Auto },
                    new Shading { Val = ShadingPatternValues.Clear, Color = "auto", Fill = fillHex }
                );

                var tbl = new Table(
                    new TableProperties(
                        new TableBorders(
                            new TopBorder() { Val = BorderValues.Single, Size = 8 },
                            new LeftBorder() { Val = BorderValues.Single, Size = 8 },
                            new BottomBorder() { Val = BorderValues.Single, Size = 8 },
                            new RightBorder() { Val = BorderValues.Single, Size = 8 },
                            new InsideHorizontalBorder() { Val = BorderValues.Single, Size = 8 },
                            new InsideVerticalBorder() { Val = BorderValues.Single, Size = 8 }
                        ),
                        new TableWidth() { Type = TableWidthUnitValues.Auto }
                    ),
                    new TableGrid(new GridColumn()),
                    new TableRow(
                        new TableCell(
                            cellProps,
                            // Título (negrita)
                            new Paragraph(
                                new Run(
                                    new RunProperties(new Bold()),
                                    new Text(title) { Space = SpaceProcessingModeValues.Preserve }
                                )
                            ),
                            // Cuerpo
                            new Paragraph(
                                new Run(
                                    new Text(body) { Space = SpaceProcessingModeValues.Preserve }
                                )
                            )
                        )
                    )
                );

                anchor.InsertAfterSelf(tbl);

                // Solo agrego separador entre cards (no después de la última) para no empujar otra página
                if (i < cards.Count - 1)
                {
                    var sep = new Paragraph(new Run(new Text(""))); // separador visual
                    tbl.InsertAfterSelf(sep);
                    anchor = sep;
                }
                else
                {
                    anchor = tbl;
                }
            }
        }




        static void InsertPageBreakBeforeBookmark(MainDocumentPart main, string bookmarkName)
        {
            if (main?.Document?.Body == null || string.IsNullOrWhiteSpace(bookmarkName)) return;

            var bmStart = main.Document.Body
                .Descendants<BookmarkStart>()
                .FirstOrDefault(b => string.Equals(b.Name?.Value, bookmarkName, StringComparison.Ordinal));

            if (bmStart == null) return;

            // Párrafo ancla (si el bookmark está dentro de tabla, igual funciona)
            var para = bmStart.Ancestors<Paragraph>().FirstOrDefault();
            if (para == null)
            {
                var anchor = bmStart.Parent ?? (OpenXmlElement)main.Document.Body;
                var wrapper = new Paragraph(new Run(new Text(""))); // párrafo vacío
                anchor.InsertBeforeSelf(wrapper);
                para = wrapper;
            }

            // ¿Ya hay un page break justo antes?
            var prev = para.PreviousSibling<Paragraph>();
            bool alreadyHasBreak =
                (prev != null && HasPageBreak(prev)) ||
                (para.ParagraphProperties?.PageBreakBefore != null);

            if (!alreadyHasBreak)
            {
                var pageBreak = new Paragraph(new Run(new Break() { Type = BreakValues.Page }));
                para.InsertBeforeSelf(pageBreak);
            }

            // Colapsar saltos consecutivos que puedan haber quedado
            CollapseConsecutivePageBreaks(main);
        }


        
        // Construye las “cajitas” del programa a partir de un texto plano.
        // Si no hay separadores “DÍA n”, crea una sola tarjeta con título “DÍA 1”.
        static List<(string title, string body)> BuildItineraryCards(string itinerarioPlano)
        {
            var res = new List<(string, string)>();
            if (string.IsNullOrWhiteSpace(itinerarioPlano)) return res;

            var lines = itinerarioPlano.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder();
            string title = "";

            foreach (var l in lines)
            {
                var line = l?.Trim() ?? "";
                if (line.StartsWith("DÍA ", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("DIA ", StringComparison.OrdinalIgnoreCase)) // por si no lleva tilde
                {
                    if (!string.IsNullOrWhiteSpace(title))
                        res.Add((title, sb.ToString().Trim()));

                    title = line.ToUpperInvariant();
                    sb.Clear();
                }
                else
                {
                    if (!string.IsNullOrEmpty(line))
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(line);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(title))
                res.Add((title, sb.ToString().Trim()));

            if (res.Count == 0)
                res.Add(("DÍA 1", itinerarioPlano.Trim()));

            return res;
        }

      
        // Separa "Nombre - algo: medio" → (Nombre, medio) | si no hay " - ", lo toma como medio

        // Inserta filas de turistas entre el header y la fila de totales,
        // SIN mover la fila inferior ("Fecha Inicio / Fecha Fin / Total").
        private static IEnumerable<string> SplitLines(string? txt)
        {
            txt ??= "";
            var parts = txt.Replace("\r\n", "\n")
                           .Split('\n', StringSplitOptions.None)
                           .SelectMany(l => l.Split('•'))
                           .Select(s => s.Trim())
                           .Where(s => !string.IsNullOrWhiteSpace(s));
            foreach (var p in parts)
                yield return p.StartsWith("•") ? p : $"• {p}";
        }

        static bool HasPageBreak(Paragraph p)
        {
            if (p == null) return false;
            if (p.ParagraphProperties?.PageBreakBefore != null) return true;
            return p.Descendants<Break>().Any(b => b.Type == null || b.Type.Value == BreakValues.Page);
        }

        // ===================== REFORZADORES ANTI-HOJAS-EN-BLANCO =====================

        // ¿El párrafo es SOLO un salto de página (o PageBreakBefore)?
        private static bool IsOnlyPageBreakParagraph(DocumentFormat.OpenXml.Wordprocessing.Paragraph p)
        {
            if (p == null) return false;
            var hasPbProp = p.ParagraphProperties?.PageBreakBefore != null;
            var hasBreakRun = p.Descendants<DocumentFormat.OpenXml.Wordprocessing.Break>()
                               .Any(b => b.Type == null || b.Type.Value == DocumentFormat.OpenXml.Wordprocessing.BreakValues.Page);
            var text = string.Concat(p.Descendants<DocumentFormat.OpenXml.Wordprocessing.Text>().Select(t => t.Text ?? ""));
            return (hasPbProp || hasBreakRun) && string.IsNullOrWhiteSpace(text);
        }

        // Deja EXACTAMENTE 1 salto de página inmediatamente antes del bookmark indicado.
        private static void NormalizeSinglePageBreakBeforeBookmark(MainDocumentPart main, string bookmarkName)
        {
            var body = main.Document.Body;
            var bmStart = body.Descendants<DocumentFormat.OpenXml.Wordprocessing.BookmarkStart>()
                              .FirstOrDefault(b => b.Name?.Value == bookmarkName);
            if (bmStart == null) return;

            // Párrafo ancla del bookmark (si no hay, insertamos uno vacío para anclar)
            var anchorPara = bmStart.Ancestors<DocumentFormat.OpenXml.Wordprocessing.Paragraph>().FirstOrDefault();
            if (anchorPara == null)
            {
                var wrapper = new DocumentFormat.OpenXml.Wordprocessing.Paragraph(
                    new DocumentFormat.OpenXml.Wordprocessing.Run(
                        new DocumentFormat.OpenXml.Wordprocessing.Text("")));
                (bmStart.Parent ?? (OpenXmlElement)body).InsertBeforeSelf(wrapper);
                anchorPara = wrapper;
            }

            // Recorre hacia atrás y comprime los saltos consecutivos a UNO solo
            var cursor = anchorPara.PreviousSibling<DocumentFormat.OpenXml.Wordprocessing.Paragraph>();
            bool sawOne = false;
            while (cursor != null && IsOnlyPageBreakParagraph(cursor))
            {
                var prev = cursor.PreviousSibling<DocumentFormat.OpenXml.Wordprocessing.Paragraph>();
                if (!sawOne)
                {
                    // dejamos ESTE como el único
                    sawOne = true;
                }
                else
                {
                    cursor.Remove(); // duplicado
                }
                cursor = prev;
            }

            // Si no vimos ninguno, insertamos uno (queremos exactamente 1)
            if (!sawOne)
            {
                var pageBreak = new DocumentFormat.OpenXml.Wordprocessing.Paragraph(
                    new DocumentFormat.OpenXml.Wordprocessing.Run(
                        new DocumentFormat.OpenXml.Wordprocessing.Break()
                        { Type = DocumentFormat.OpenXml.Wordprocessing.BreakValues.Page }));
                anchorPara.InsertBeforeSelf(pageBreak);
            }
        }

        // Elimina el ÚLTIMO párrafo si es SÓLO un salto de página (evita página final en blanco)
        private static void RemoveTrailingFinalPageBreak(MainDocumentPart main)
        {
            var body = main.Document.Body;
            var paras = body.Elements<DocumentFormat.OpenXml.Wordprocessing.Paragraph>().ToList();
            if (paras.Count == 0) return;

            var last = paras[^1];
            if (IsOnlyPageBreakParagraph(last))
                last.Remove();
        }

        // Si entre A y B quedó un párrafo con SOLO salto de página, lo retira (no aporta contenido).
        private static void RemoveLoneBreakBetweenBookmarks(MainDocumentPart main, string bookmarkA, string bookmarkB)
        {
            var body = main.Document.Body;
            var a = body.Descendants<DocumentFormat.OpenXml.Wordprocessing.BookmarkStart>()
                        .FirstOrDefault(b => b.Name?.Value == bookmarkA);
            var b = body.Descendants<DocumentFormat.OpenXml.Wordprocessing.BookmarkStart>()
                        .FirstOrDefault(b => b.Name?.Value == bookmarkB);
            if (a == null || b == null) return;

            // desde el contenedor de A hacia adelante hasta B
            var stopParent = b.Parent ?? (OpenXmlElement)body;
            for (var node = (a.Parent ?? (OpenXmlElement)body).NextSibling(); node != null && node != stopParent; node = node.NextSibling())
            {
                if (node is DocumentFormat.OpenXml.Wordprocessing.Paragraph p && IsOnlyPageBreakParagraph(p))
                {
                    // Elimina "cortes huérfanos" intermedios
                    var next = node.NextSibling();
                    p.Remove();
                    node = next;
                    if (node == null || node == stopParent) break;
                }
            }
        }

        // Compacta todo: sin duplicados, 1 break antes de cada sección, nada sobrante al final.
        private static void NormalizeNoBlankPages(MainDocumentPart main)
        {
            // Garantiza exactamente 1 salto antes de estas secciones
            NormalizeSinglePageBreakBeforeBookmark(main, "BM_ITINERARIO");
            NormalizeSinglePageBreakBeforeBookmark(main, "BM_UBICACION");

            // Quita breaks sueltos entre secciones (evita “páginas” medias sin contenido)
            RemoveLoneBreakBetweenBookmarks(main, "BM_ITINERARIO", "BM_UBICACION");

            // Ya tienes colapsado de duplicados y trim de párrafos, añadimos limpieza final
            RemoveTrailingFinalPageBreak(main);
        }


        // Elimina secuencias de saltos de página y deja uno solo.
        static void CollapseConsecutivePageBreaks(MainDocumentPart main)
        {
            var body = main.Document.Body;
            var paras = body.Elements<Paragraph>().ToList();
            bool prevWasBreak = false;

            foreach (var p in paras)
            {
                bool curIsBreakOnly = IsOnlyPageBreakParagraph(p);
                if (curIsBreakOnly && prevWasBreak)
                {
                    p.Remove(); // duplicado, quita
                    continue;
                }
                prevWasBreak = curIsBreakOnly;
            }
        }

        // Quita párrafos vacíos al final del documento (Word deja siempre uno, así que dejamos el último).
        static void TrimTrailingEmptyParagraphs(MainDocumentPart main)
        {
            var body = main.Document.Body;
            var paras = body.Elements<Paragraph>().ToList();
            for (int i = paras.Count - 1; i >= 1; i--) // deja al menos el último
            {
                var p = paras[i];
                string txt = string.Concat(p.Descendants<Text>().Select(t => t.Text ?? ""));
                bool hasBreak = p.Descendants<Break>().Any();
                bool hasAnything = !string.IsNullOrWhiteSpace(txt) || hasBreak || p.ParagraphProperties?.PageBreakBefore != null;

                if (!hasAnything)
                    p.Remove();
                else
                    break;
            }
        }

        // Busca una celda cuyo texto contenga 'needle' y devuelve el Fill de su sombreado (si existe).
        static string? TryGetSectionShadingHex(MainDocumentPart main, string needle)
        {
            needle = (needle ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(needle)) return null;

            foreach (var cell in main.Document.Body.Descendants<TableCell>())
            {
                var text = cell.InnerText?.Trim().ToLowerInvariant() ?? "";
                if (text.Contains(needle))
                {
                    var fill = cell.TableCellProperties?.Shading?.Fill?.Value;
                    if (!string.IsNullOrWhiteSpace(fill)) return fill;
                }
            }
            return null;
        }

        public async Task<bool> ActualizarDocumentoReservaEnSitioAsync(long idReserva)
        {
            var url = await ActualizarDocumentoReservaEnSitioAsync(
                idReserva,
                detallePlan: null,
                noIncluye: null,
                recomendaciones: null,
                itinerarioPlano: null
            );

            // true si se actualizó en el mismo archivo (o se generó en caso de no existir)
            return !string.IsNullOrWhiteSpace(url);
        }


        public async Task<string?> ActualizarDocumentoReservaEnSitioAsync(
    long idReserva,
    string? detallePlan,
    string? noIncluye,
    string? recomendaciones,
    string? itinerarioPlano)
        {
            // 1) Traer la reserva para obtener DocumentoURL
            var r = await _client
                .From<Reserva>()
                .Filter("idReserva", Supabase.Postgrest.Constants.Operator.Equals, idReserva)
                .Single() ?? throw new InvalidOperationException($"No existe la reserva {idReserva}");

            // Si no hay URL previa -> usa tu generador original (no tocamos tus nombres)
            var fileId = ExtractDriveFileIdRobusto(r.DocumentoURL);
            if (string.IsNullOrWhiteSpace(fileId))
                return await GenerarDocumentoReservaAsync(idReserva,
                    detallePlan ?? "", noIncluye ?? "", recomendaciones ?? "", itinerarioPlano ?? "");

            // 2) Descarga el DOCX desde Drive a un temporal
            var drive = await GoogleDriveOAuthHelper.BuildServiceAsync(_oauthClientSecretPath);
            var tmpPath = Path.Combine(Path.GetTempPath(), $"Reserva_{idReserva}_edit.docx");
            using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write))
            {
                var getReq = drive.Files.Get(fileId);
                await getReq.DownloadAsync(fs);
            }

            // 3) Editar EN SITIO el .docx (solo campos; NO tocamos itinerario/servicios/recomendaciones salvo que mandes nuevos)
            using (var doc = WordprocessingDocument.Open(tmpPath, true))
            {
                var main = doc.MainDocumentPart!;

                // Asegurar que, a partir de ahora, todo campo “transaccional” quede marcado por bookmark.
                // Si el DOC no los tiene (fue generado con tokens), los creamos ahora y reemplazamos.
                // Si ya los tiene (generación previa), solo actualizamos su texto interno.

                // Contacto (Nombre y Medio)
                var (cNombre, cMedio) = SplitContacto(r.Contacto);
                WrapTokenWithBookmarkAndReplace(main, "{{CONTACTO_NOMBRE}}", "MK_CONTACTO_NOMBRE",
                    string.IsNullOrWhiteSpace(cNombre) ? "        " : cNombre + "   ");
                WrapTokenWithBookmarkAndReplace(main, "{{CONTACTO_MEDIO}}", "MK_CONTACTO_MEDIO", cMedio ?? "");
                UpdateBookmarkTextIfExists(main, "MK_CONTACTO_NOMBRE",
                    string.IsNullOrWhiteSpace(cNombre) ? "        " : cNombre + "   ");
                UpdateBookmarkTextIfExists(main, "MK_CONTACTO_MEDIO", cMedio ?? "");

                // Hotel / Encargado / Nota / Fechas / Total / Id
                string encargadoNombre = await ObtenerEncargadoNombreAsync(r.IdUsuario);
                WrapTokenWithBookmarkAndReplace(main, "{{HOTEL}}", "MK_HOTEL", string.IsNullOrWhiteSpace(r.Hotel) ? "Sin hotel" : r.Hotel!);
                WrapTokenWithBookmarkAndReplace(main, "{{ENCARGADO}}", "MK_ENCARGADO", encargadoNombre);
                WrapTokenWithBookmarkAndReplace(main, "{{NOTA}}", "MK_NOTA", r.Nota ?? "");
                WrapTokenWithBookmarkAndReplace(main, "{{FECHA_INICIO}}", "MK_FECHA_INICIO", r.FechaInicio.ToString("yyyy-MM-dd"));
                WrapTokenWithBookmarkAndReplace(main, "{{FECHA_FIN}}", "MK_FECHA_FIN", r.FechaFin.ToString("yyyy-MM-dd"));
                WrapTokenWithBookmarkAndReplace(main, "{{TOTAL}}", "MK_TOTAL", r.Total.ToString("0.00"));
                WrapTokenWithBookmarkAndReplace(main, "{{RESERVA_ID}}", "MK_RESERVA_ID", r.IdReserva.ToString());

                UpdateBookmarkTextIfExists(main, "MK_HOTEL", string.IsNullOrWhiteSpace(r.Hotel) ? "Sin hotel" : r.Hotel!);
                UpdateBookmarkTextIfExists(main, "MK_ENCARGADO", encargadoNombre);
                UpdateBookmarkTextIfExists(main, "MK_NOTA", r.Nota ?? "");
                UpdateBookmarkTextIfExists(main, "MK_FECHA_INICIO", r.FechaInicio.ToString("yyyy-MM-dd"));
                UpdateBookmarkTextIfExists(main, "MK_FECHA_FIN", r.FechaFin.ToString("yyyy-MM-dd"));
                UpdateBookmarkTextIfExists(main, "MK_TOTAL", r.Total.ToString("0.00"));
                UpdateBookmarkTextIfExists(main, "MK_RESERVA_ID", r.IdReserva.ToString());

                // Bloques multilínea: SOLO si mandas texto nuevo, se reemplaza; si mandas "" o null se conserva lo que haya en el DOC
                if (!string.IsNullOrWhiteSpace(detallePlan))
                    ReplaceTokenWithLinesAcrossRuns(main, "{{DETALLE_PLAN}}", SplitLines(detallePlan));
                if (!string.IsNullOrWhiteSpace(noIncluye))
                    ReplaceTokenWithLinesAcrossRuns(main, "{{NO_INCLUYE}}", SplitLines(noIncluye));
                if (!string.IsNullOrWhiteSpace(recomendaciones))
                    ReplaceTokenWithLinesAcrossRuns(main, "{{RECOMENDACIONES}}", SplitLines(recomendaciones));

                // Itinerario: si NO mandas texto -> NO tocar (conserva edición manual).
                // Si mandas, limpia tarjetas previas y escribe nuevas (misma lógica de tu generador).
                if (!string.IsNullOrWhiteSpace(itinerarioPlano))
                {
                    EnsureSinglePageBreakBeforeBookmark(main, "BM_ITINERARIO");
                    ClearItineraryCardsAfterBookmark(main, "BM_ITINERARIO");
                    var cards = BuildItineraryCards(itinerarioPlano);
                    InsertItineraryCards(main, "BM_ITINERARIO", cards);
                }
                else
                {
                    EnsureSinglePageBreakBeforeBookmark(main, "BM_ITINERARIO");
                }

                // Tabla de turistas (sí se regenera porque es dato transaccional)
                var tRows = (await _client.From<TuristaRow>()
                    .Select("idTurista,idReserva,idPersona,nacionalidad,documentoIdentidad,restriccionAlimento")
                    .Filter("idReserva", Supabase.Postgrest.Constants.Operator.Equals, idReserva)
                    .Get()).Models ?? new List<TuristaRow>();

                var perDict = await MapearPersonasDeTuristasAsync(tRows);
                var filasTuristas = new List<string[]>();
                int idx = 1;
                foreach (var t in tRows)
                {
                    string nombre = "";
                    if (t.IdPersona.HasValue && perDict.TryGetValue(t.IdPersona.Value, out var p))
                        nombre = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();

                    filasTuristas.Add(new[]
                    {
                idx.ToString(),
                nombre,
                t.DocumentoIdentidad ?? "",
                t.Nacionalidad ?? "",
                t.RestriccionAlimento ?? ""
            });
                    idx++;
                }
                if (filasTuristas.Count > 0)
                    FillTouristTablePreservingFooter(main, "BM_TURISTAS", filasTuristas);

                // Ubicación: garantizar su hoja (no duplica)
                EnsureSinglePageBreakBeforeBookmark(main, "BM_UBICACION");

                // Limpieza anti-hojas en blanco
                CollapseConsecutivePageBreaks(main);
                TrimTrailingEmptyParagraphs(main);

                main.Document.Save();
            }

            // 4) Subir al MISMO archivo (Update), no crea uno nuevo
            using (var fsUp = new FileStream(tmpPath, FileMode.Open, FileAccess.Read))
            {
                var meta = new Google.Apis.Drive.v3.Data.File { Name = $"Reserva_{idReserva}.docx" };
                var update = (await GoogleDriveOAuthHelper.BuildServiceAsync(_oauthClientSecretPath))
                    .Files.Update(meta, fileId!, fsUp, "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
                update.Fields = "id, webViewLink, webContentLink";
                var result = await update.UploadAsync();
                if (result.Exception != null) throw result.Exception;
            }
            return r.DocumentoURL; // misma URL
        }


        private async Task<string> ObtenerEncargadoNombreAsync(long idUsuario)
        {
            if (idUsuario <= 0) return "";
            var u = (await _client.From<UsuarioRow>()
                .Select("idUsuario,idPersona")
                .Filter("idUsuario", Supabase.Postgrest.Constants.Operator.Equals, idUsuario)
                .Get()).Models.FirstOrDefault();
            if (u?.IdPersona is long pid && pid > 0)
            {
                var p = (await _client.From<PersonaRow>()
                    .Select("idPersona,nombres,primerApellido,segundoApellido")
                    .Filter("idPersona", Supabase.Postgrest.Constants.Operator.Equals, pid)
                    .Get()).Models.FirstOrDefault();
                if (p != null) return $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}".Trim();
            }
            return "";
        }

        private async Task<Dictionary<long, PersonaRow>> MapearPersonasDeTuristasAsync(List<TuristaRow> tRows)
        {
            var idsPer = tRows.Where(t => t.IdPersona.HasValue).Select(t => (object)t.IdPersona!.Value).Distinct().ToArray();
            var map = new Dictionary<long, PersonaRow>();
            if (idsPer.Length > 0)
            {
                var pers = (await _client.From<PersonaRow>()
                    .Select("idPersona,nombres,primerApellido,segundoApellido,ci")
                    .Filter("idPersona", Supabase.Postgrest.Constants.Operator.In, idsPer)
                    .Get()).Models ?? new List<PersonaRow>();
                foreach (var p in pers) map[p.IdPersona] = p;
            }
            return map;
        }

        static void UpdateBookmarkTextIfExists(MainDocumentPart main, string mkName, string value)
        {
            var body = main.Document.Body;
            var bms = body.Descendants<BookmarkStart>().Where(b => b.Name?.Value == mkName).ToList();
            foreach (var bm in bms)
            {
                var end = body.Descendants<BookmarkEnd>().FirstOrDefault(e => e.Id?.Value == bm.Id?.Value);
                if (end == null) continue;

                // todos los runs entre start y end
                var toReplace = new List<OpenXmlElement>();
                for (var node = bm.NextSibling(); node != null && node != end; node = node.NextSibling())
                    toReplace.Add(node);

                foreach (var n in toReplace) n.Remove();

                var run = new DocumentFormat.OpenXml.Wordprocessing.Run(
                    new DocumentFormat.OpenXml.Wordprocessing.Text(value)
                    { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });
                end.InsertBeforeSelf(run);
            }
        }

        static void WrapTokenWithBookmarkAndReplace(MainDocumentPart main, string token, string mkName, string value)
        {
            foreach (var para in main.Document.Body.Descendants<DocumentFormat.OpenXml.Wordprocessing.Paragraph>())
            {
                var runs = para.Elements<DocumentFormat.OpenXml.Wordprocessing.Run>().ToList();
                if (runs.Count == 0) continue;

                var sb = new StringBuilder();
                foreach (var r in runs)
                    foreach (var t in r.Elements<DocumentFormat.OpenXml.Wordprocessing.Text>())
                        sb.Append(t.Text);
                var joined = sb.ToString();
                int pos = joined.IndexOf(token, StringComparison.Ordinal);
                if (pos < 0) continue;

                // reconstruir: antes + valor + después
                string before = joined.Substring(0, pos);
                string after = joined.Substring(pos + token.Length);

                foreach (var r in runs) r.Remove();

                var rBefore = new DocumentFormat.OpenXml.Wordprocessing.Run(
                    new DocumentFormat.OpenXml.Wordprocessing.Text(before)
                    { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });

                var rValue = new DocumentFormat.OpenXml.Wordprocessing.Run(
                    new DocumentFormat.OpenXml.Wordprocessing.Text(value)
                    { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });

                var rAfter = new DocumentFormat.OpenXml.Wordprocessing.Run(
                    new DocumentFormat.OpenXml.Wordprocessing.Text(after)
                    { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });

                // Bookmark: en tu versión, Id es StringValue
                var idStr = new Random().Next(10000, 99999).ToString();
                var bStart = new BookmarkStart() { Name = mkName, Id = idStr };
                var bEnd = new BookmarkEnd() { Id = idStr };

                para.AppendChild(rBefore);
                para.AppendChild(bStart);
                para.AppendChild(rValue);
                para.AppendChild(bEnd);
                para.AppendChild(rAfter);
                return;
            }
        }
        static void EnsureSinglePageBreakBeforeBookmark(MainDocumentPart main, string bookmarkName)
        {
            if (main?.Document?.Body == null || string.IsNullOrWhiteSpace(bookmarkName)) return;

            var bmStart = main.Document.Body
                .Descendants<BookmarkStart>()
                .FirstOrDefault(b => string.Equals(b.Name?.Value, bookmarkName, StringComparison.Ordinal));

            if (bmStart == null) return;

            // Párrafo “ancla”
            var para = bmStart.Ancestors<Paragraph>().FirstOrDefault();
            if (para == null)
            {
                var anchor = bmStart.Parent ?? (OpenXmlElement)main.Document.Body;
                var wrapper = new Paragraph(new Run(new Text("")));
                anchor.InsertBeforeSelf(wrapper);
                para = wrapper;
            }

            // ¿Ya hay un salto inmediatamente antes?
            var prev = para.PreviousSibling<Paragraph>();
            bool alreadyHasBreak =
                (prev != null && IsOnlyPageBreakParagraph(prev)) ||
                (para.ParagraphProperties?.PageBreakBefore != null);

            if (!alreadyHasBreak)
            {
                var pageBreak = new Paragraph(new Run(new Break() { Type = BreakValues.Page }));
                para.InsertBeforeSelf(pageBreak);
            }

            // Colapsar duplicados si los hubiera
            CollapseConsecutivePageBreaks(main);
        }

        // Limpia las tarjetas/tablas de itinerario generadas justo después del bookmark,
        // sin tocar contenido manual de usuario que esté en otras secciones.
        static void ClearItineraryCardsAfterBookmark(MainDocumentPart main, string bookmarkName)
        {
            if (main?.Document?.Body == null || string.IsNullOrWhiteSpace(bookmarkName)) return;

            var body = main.Document.Body;
            var bmStart = body.Descendants<BookmarkStart>()
                              .FirstOrDefault(b => b.Name?.Value == bookmarkName);
            if (bmStart == null) return;

            // Punto de inicio: el nodo inmediatamente después del párrafo del bookmark
            OpenXmlElement start = bmStart.Ancestors<Paragraph>().FirstOrDefault() ?? bmStart.Parent;
            if (start == null) start = bmStart;

            var toDelete = new List<OpenXmlElement>();
            for (var node = start.NextSibling(); node != null; node = node.NextSibling())
            {
                // Nos detenemos si encontramos:
                // - otro bookmark conocido (ubicación), o
                // - un salto de página explícito, o
                // - una tabla que contenga el texto "Detalle del plan" (ya es la siguiente sección)
                if (node is Paragraph p)
                {
                    if (IsOnlyPageBreakParagraph(p)) break;

                    var text = string.Concat(p.Descendants<Text>().Select(t => t.Text ?? ""));
                    if (!string.IsNullOrWhiteSpace(text) &&
                        (text.Contains("Detalle del plan", StringComparison.OrdinalIgnoreCase) ||
                         text.Contains("Servicios no incluidos", StringComparison.OrdinalIgnoreCase) ||
                         text.Contains("Recomendaciones", StringComparison.OrdinalIgnoreCase)))
                        break;
                }

                if (node is Table)
                {
                    toDelete.Add(node);
                    continue;
                }

                // separadores vacíos añadidos entre tarjetas
                if (node is Paragraph par)
                {
                    var txt = string.Concat(par.Descendants<Text>().Select(t => t.Text ?? ""));
                    bool onlyEmpty = string.IsNullOrWhiteSpace(txt) && !par.Descendants<BookmarkStart>().Any();
                    if (onlyEmpty) { toDelete.Add(node); continue; }
                }

                // Si aparece el bookmark de ubicación, nos detenemos
                if (node.Descendants<BookmarkStart>().Any(b => b.Name?.Value == "BM_UBICACION"))
                    break;
            }

            foreach (var n in toDelete) n.Remove();
        }
        static void FillTouristTablePreservingFooter(MainDocumentPart main, string bookmarkName, List<string[]> dataRows)
        {
            var bmStart = main.Document.Body
                .Descendants<DocumentFormat.OpenXml.Wordprocessing.BookmarkStart>()
                .FirstOrDefault(b => b.Name?.Value == bookmarkName);
            if (bmStart == null) return;

            var table = bmStart.Ancestors<DocumentFormat.OpenXml.Wordprocessing.Table>().FirstOrDefault();
            var rowWithBookmark = bmStart.Ancestors<DocumentFormat.OpenXml.Wordprocessing.TableRow>().FirstOrDefault();
            if (table == null || rowWithBookmark == null) return;

            // Fila pie (la que tiene "Fecha Inicio" en su primera celda)
            var footerRow = table.Elements<DocumentFormat.OpenXml.Wordprocessing.TableRow>()
                                 .FirstOrDefault(tr =>
                                 {
                                     var firstCellText = tr.Elements<DocumentFormat.OpenXml.Wordprocessing.TableCell>()
                                                           .FirstOrDefault()?
                                                           .InnerText?
                                                           .Trim() ?? "";
                                     return firstCellText.Equals("Fecha Inicio", StringComparison.OrdinalIgnoreCase);
                                 });

            // 1) Primera fila de datos: uso la fila del bookmark
            FillRowTexts(rowWithBookmark, dataRows[0]);

            // 2) Resto: clonar la fila del bookmark e insertar antes del pie
            for (int i = 1; i < dataRows.Count; i++)
            {
                var clone = (DocumentFormat.OpenXml.Wordprocessing.TableRow)rowWithBookmark.CloneNode(true);
                FillRowTexts(clone, dataRows[i]);

                if (footerRow != null)
                    table.InsertBefore(clone, footerRow);
                else
                    table.AppendChild(clone);
            }
        }
        static void FillRowTexts(DocumentFormat.OpenXml.Wordprocessing.TableRow row, string[] cells)
        {
            var tCells = row.Elements<DocumentFormat.OpenXml.Wordprocessing.TableCell>().ToList();
            int count = Math.Min(cells.Length, tCells.Count);

            for (int i = 0; i < count; i++)
            {
                var cell = tCells[i];
                // Limpia la celda y crea un solo párrafo/run/text
                cell.RemoveAllChildren<DocumentFormat.OpenXml.Wordprocessing.Paragraph>();
                var p = new DocumentFormat.OpenXml.Wordprocessing.Paragraph();
                var r = new DocumentFormat.OpenXml.Wordprocessing.Run();
                var tx = new DocumentFormat.OpenXml.Wordprocessing.Text(cells[i] ?? "")
                { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve };
                r.Append(tx);
                p.Append(r);
                cell.Append(p);
            }
        }
        private static (string nombre, string medio) SplitContacto(string? contacto)
        {
            if (string.IsNullOrWhiteSpace(contacto)) return ("", "");
            var txt = contacto.Trim();

            var idx = txt.IndexOf(" - ", StringComparison.Ordinal);
            if (idx > 0)
            {
                var nombre = txt.Substring(0, idx).Trim();
                var resto = txt.Substring(idx + 3).Trim();
                var idx2 = resto.IndexOf(':');
                if (idx2 > 0) resto = resto.Substring(idx2 + 1).Trim();
                return (nombre, resto);
            }
            return ("", txt);
        }
        // Inserta varias líneas dentro del mismo run donde estaba el token.
        // Conserva el texto "antes" y "después" sin mover la maquetación.
        private static void ReplaceTokenWithLinesAcrossRuns(
    MainDocumentPart main, string token, IEnumerable<string> lines)
        {
            var lineList = lines?.ToList() ?? new List<string>();
            if (lineList.Count == 0) lineList.Add("");

            foreach (var para in main.Document.Body.Descendants<DocumentFormat.OpenXml.Wordprocessing.Paragraph>())
            {
                var runs = para.Elements<DocumentFormat.OpenXml.Wordprocessing.Run>().ToList();
                if (runs.Count == 0) continue;

                var sb = new StringBuilder();
                foreach (var r in runs)
                    foreach (var t in r.Elements<DocumentFormat.OpenXml.Wordprocessing.Text>())
                        sb.Append(t.Text);

                var joined = sb.ToString();
                int pos = joined.IndexOf(token, StringComparison.Ordinal);
                if (pos < 0) continue;

                // reconstruimos: antes + (líneas con Break) + después
                string before = joined.Substring(0, pos);
                string after = joined.Substring(pos + token.Length);

                foreach (var r in runs) r.Remove();

                var mergedRun = new DocumentFormat.OpenXml.Wordprocessing.Run();
                if (!string.IsNullOrEmpty(before))
                    mergedRun.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.Text(before)
                    { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });

                bool first = true;
                foreach (var line in lineList)
                {
                    if (!first) mergedRun.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.Break());
                    first = false;
                    mergedRun.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.Text(line)
                    { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });
                }

                if (!string.IsNullOrEmpty(after))
                    mergedRun.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.Text(after)
                    { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve });

                para.AppendChild(mergedRun);
            }
        }
        private static void ReplaceTokensAcrossRuns(MainDocumentPart main, Dictionary<string, string> map)
        {
            foreach (var para in main.Document.Body.Descendants<DocumentFormat.OpenXml.Wordprocessing.Paragraph>())
            {
                var runs = para.Elements<DocumentFormat.OpenXml.Wordprocessing.Run>().ToList();
                if (runs.Count == 0) continue;

                // Concatenar el texto de todos los Text del párrafo
                var sb = new StringBuilder();
                var textNodes = new List<DocumentFormat.OpenXml.Wordprocessing.Text>();
                foreach (var run in runs)
                {
                    foreach (var t in run.Elements<DocumentFormat.OpenXml.Wordprocessing.Text>())
                    {
                        textNodes.Add(t);
                        sb.Append(t.Text);
                    }
                }
                var joined = sb.ToString();
                bool any = false;

                foreach (var kv in map)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    if (joined.Contains(kv.Key))
                    {
                        joined = joined.Replace(kv.Key, kv.Value ?? "");
                        any = true;
                    }
                }

                if (!any) continue;

                // Si hubo cambios, dejamos el párrafo con un solo run/text y el texto reemplazado
                foreach (var r in runs) r.Remove();
                var newRun = new DocumentFormat.OpenXml.Wordprocessing.Run(
                    new DocumentFormat.OpenXml.Wordprocessing.Text(joined)
                    {
                        Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve
                    });
                para.AppendChild(newRun);
            }
        }

        /* ===================================================================== FIN ZONA DE DOCUMENTOS ===================================================================== */
        public async Task ActualizarReservaDocumentoUrlAsync(long idReserva, string documentoUrl)
        {
            var resp = await _client
                .From<Reserva>()
                .Filter("idReserva", Supabase.Postgrest.Constants.Operator.Equals, idReserva)
                .Set(r => r.DocumentoURL, documentoUrl)
                .Update();

            if (resp.Models == null || resp.Models.Count == 0)
                throw new InvalidOperationException("No se pudo actualizar documentoURL en la reserva.");
        }

        public async Task<bool> BorrarUsuarioAsync(long idUsuario)
        {
            var res = await _client.From<UsuarioRow>()
                .Filter("idUsuario", Operator.Equals, idUsuario)
                .Set(x => x.Estado, (short)0)
                .Set(x => x.FechaActualizacion, DateTimeOffset.UtcNow)
                .Update();

            if (res?.ResponseMessage?.IsSuccessStatusCode != true)
            {
                var body = await res!.ResponseMessage!.Content.ReadAsStringAsync();
                throw new Exception($"Soft delete {(int)res.ResponseMessage.StatusCode}: {body}");
            }

            var after = (await _client.From<UsuarioRow>()
                                      .Select("estado")
                                      .Filter("idUsuario", Operator.Equals, idUsuario)
                                      .Get()).Models.FirstOrDefault();

            return after?.Estado == 0;
        }

       public async Task<List<UserPersonaVM>> ObtenerUsuariosConPersonaAsync(string filtro = "", bool verInactivos = false)
{
    // OJO: usar int, NO short (la librería no acepta short en Filter)
    int estado = verInactivos ? 0 : 1;

    // 1) Traer usuarios filtrados por estado
    var usuariosResp = await _client.From<UsuarioRow>()
        .Select("idUsuario,idPersona,nombreUsuario,correoElectronico,rol,estado")
        .Filter("estado", Supabase.Postgrest.Constants.Operator.Equals, estado)
        .Get();

    var usuarios = usuariosResp.Models;
    if (usuarios == null || usuarios.Count == 0)
        return new List<UserPersonaVM>();

    // 2) Traer todas las personas (evitamos IN)
    var personasResp = await _client.From<PersonaRow>()
        .Select("idPersona,nombres,primerApellido,segundoApellido,ci")
        .Get();

    var personas = personasResp.Models;
    if (personas == null || personas.Count == 0)
        return new List<UserPersonaVM>();

    // 3) Join en memoria + filtro de texto
    string f = (filtro ?? "").Trim().ToLower();

    var results =
        (from u in usuarios
         where u.IdPersona.HasValue
         join p in personas on u.IdPersona.Value equals p.IdPersona
         let nombreCompleto = $"{p.Nombres} {p.PrimerApellido} {p.SegundoApellido}"
                                .Replace("  ", " ")
                                .Trim()
         where string.IsNullOrWhiteSpace(f)
            || nombreCompleto.ToLower().Contains(f)
            || (u.NombreUsuario ?? "").ToLower().Contains(f)
            || (u.CorreoElectronico ?? "").ToLower().Contains(f)
            || (p.Ci ?? "").ToLower().Contains(f)
            || (p.Nombres ?? "").ToLower().Contains(f)
            || (p.PrimerApellido ?? "").ToLower().Contains(f)
            || (p.SegundoApellido ?? "").ToLower().Contains(f)
         orderby p.Nombres, p.PrimerApellido, p.SegundoApellido
         select new UserPersonaVM
         {
             IdUsuario = u.IdUsuario,
             IdPersona = p.IdPersona,
             NombreUsuario = u.NombreUsuario,
             CorreoElectronico = u.CorreoElectronico,
             Rol = u.Rol,
             Estado = u.Estado,
             Nombres = p.Nombres,
             PrimerApellido = p.PrimerApellido,
             SegundoApellido = p.SegundoApellido,
             Ci = p.Ci
         }).ToList();

    return results;
}

        public async Task<bool> ActualizarEstadoReservaAsync(long idReserva, int nuevoEstado)
        {
            var client = ClientOrThrow();

            // 1) Leer la fila actual completa
            var getResp = await client
                .From<ReservaRow>()
                .Select("*")
                .Filter("idReserva", Pg.Constants.Operator.Equals, idReserva)
                .Get();

            var row = getResp.Models.FirstOrDefault();
            if (row == null)
                return false;

            // 2) Cambiar solo estado
            row.Estado = (short?)nuevoEstado;

            // 3) Guardar de nuevo la fila (ya tiene contacto, total, etc.)
            var updResp = await client
                .From<ReservaRow>()
                .Update(row);

            return updResp.Models?.Any() == true;
        }


        public async Task<bool> ActivarUsuarioAsync(long idUsuario)
        {
            var res = await _client.From<UsuarioRow>()
                .Filter("idUsuario", Operator.Equals, idUsuario)
                .Set(x => x.Estado, (short)1)
                .Set(x => x.FechaActualizacion, DateTimeOffset.UtcNow)
                .Update();

            if (res?.ResponseMessage?.IsSuccessStatusCode != true)
            {
                var body = await res!.ResponseMessage!.Content.ReadAsStringAsync();
                throw new Exception($"Activar usuario {(int)res.ResponseMessage.StatusCode}: {body}");
            }

            var after = (await _client.From<UsuarioRow>()
                                      .Select("estado")
                                      .Filter("idUsuario", Operator.Equals, idUsuario)
                                      .Get()).Models.FirstOrDefault();

            return after?.Estado == 1;
        }


    }
}
