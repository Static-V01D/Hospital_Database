using HospitalAPI.Common;
using HospitalAPI.DTOs;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CitasController(CitaService servicio) : ControllerBase
    {
        // GET: api/citas?desde=2026-11-01&hasta=2026-11-30&idDoctor=3&idPaciente=7&pagina=1&tamano=50
        [HttpGet]
        public async Task<ActionResult<IEnumerable<CitaDTO>>> GetCitas([FromQuery] CitasFiltro filtro, [FromQuery] PaginacionQuery paginacion) =>
            this.Lista(await servicio.Listar(filtro, paginacion));

        // GET: api/citas/1
        [HttpGet("{id:int}")]
        public async Task<ActionResult<CitaDTO>> GetCita(int id) =>
            await servicio.Obtener(id);

        // POST: api/citas
        [HttpPost]
        [Authorize(Roles = Roles.AdminORecepcion)]
        public async Task<ActionResult<CitaDTO>> PostCita(CitaRequest request)
        {
            var creada = await servicio.Crear(request);
            return CreatedAtAction(nameof(GetCita), new { id = creada.IdCita }, creada);
        }

        // PUT: api/citas/1
        [HttpPut("{id:int}")]
        [Authorize(Roles = Roles.AdminORecepcion)]
        public async Task<IActionResult> PutCita(int id, CitaRequest request)
        {
            await servicio.Actualizar(id, request);
            return NoContent();
        }

        // DELETE: api/citas/1
        [HttpDelete("{id:int}")]
        [Authorize(Roles = Roles.AdminORecepcion)]
        public async Task<IActionResult> DeleteCita(int id)
        {
            await servicio.Borrar(id);
            return NoContent();
        }
    }
}
