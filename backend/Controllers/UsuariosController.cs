using HospitalAPI.Common;
using HospitalAPI.DTOs;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = Roles.Admin)]
    public class UsuariosController(UsuarioService servicio) : ControllerBase
    {
        // GET: api/usuarios
        [HttpGet]
        public async Task<ActionResult<IEnumerable<UsuarioDTO>>> GetUsuarios() => await servicio.Listar();

        // POST: api/usuarios
        [HttpPost]
        public async Task<ActionResult<UsuarioCreadoDTO>> PostUsuario(UsuarioCrearRequest request) =>
            StatusCode(StatusCodes.Status201Created, await servicio.Crear(request));

        // PUT: api/usuarios/{id}
        [HttpPut("{id:guid}")]
        public async Task<IActionResult> PutUsuario(Guid id, UsuarioEditarRequest request)
        {
            await servicio.Actualizar(id, request);
            return NoContent();
        }

        // POST: api/usuarios/{id}/enlace
        [HttpPost("{id:guid}/enlace")]
        public async Task<ActionResult<EnlaceDTO>> PostEnlace(Guid id) => await servicio.CrearEnlace(id);
    }

    [Route("api/[controller]")]
    [ApiController]
    public class YoController(IUsuarioActual actual) : ControllerBase
    {
        // GET: api/yo
        // Quién es la sesión y si ya puede trabajar. Responde aunque a la cuenta
        // le falte el segundo factor, para que el frontend sepa qué pedir.
        [HttpGet]
        [Authorize(Autenticacion.SoloSesion)]
        public YoDTO GetYo() => new()
        {
            Nombre = actual.Nombre,
            Rol = actual.Rol,
            Estado = actual.Estado,
        };
    }
}
