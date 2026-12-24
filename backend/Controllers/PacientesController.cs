using HospitalAPI.Common;
using HospitalAPI.DTOs;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PacientesController(PacienteService servicio) : ControllerBase
    {
        // GET: api/pacientes?buscar=rivera&pagina=1&tamano=50
        [HttpGet]
        public async Task<ActionResult<IEnumerable<PacienteDTO>>> GetPacientes([FromQuery] string? buscar, [FromQuery] PaginacionQuery paginacion) =>
            this.Lista(await servicio.Listar(buscar, paginacion));

        // GET: api/pacientes/1
        [HttpGet("{id:int}")]
        public async Task<ActionResult<PacienteDTO>> GetPaciente(int id) =>
            await servicio.Obtener(id);

        // POST: api/pacientes
        [HttpPost]
        [Authorize(Roles = Roles.AdminORecepcion)]
        public async Task<ActionResult<PacienteDTO>> CreatePaciente(PacienteRequest request)
        {
            var creado = await servicio.Crear(request);
            return CreatedAtAction(nameof(GetPaciente), new { id = creado.IdPaciente }, creado);
        }

        // PUT: api/pacientes/1
        [HttpPut("{id:int}")]
        [Authorize(Roles = Roles.AdminORecepcion)]
        public async Task<IActionResult> PutPaciente(int id, PacienteRequest request)
        {
            await servicio.Actualizar(id, request);
            return NoContent();
        }

        // DELETE: api/pacientes/1
        [HttpDelete("{id:int}")]
        [Authorize(Roles = Roles.AdminORecepcion)]
        public async Task<IActionResult> DeletePaciente(int id)
        {
            await servicio.Borrar(id);
            return NoContent();
        }
    }
}
