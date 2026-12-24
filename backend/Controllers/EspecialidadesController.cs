using HospitalAPI.Common;
using HospitalAPI.DTOs;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EspecialidadesController(EspecialidadService servicio) : ControllerBase
    {
        // GET: api/especialidades?pagina=1&tamano=50
        [HttpGet]
        public async Task<ActionResult<IEnumerable<EspecialidadDTO>>> GetEspecialidades([FromQuery] PaginacionQuery paginacion) =>
            this.Lista(await servicio.Listar(paginacion));

        // GET: api/especialidades/1
        [HttpGet("{id:int}")]
        public async Task<ActionResult<EspecialidadDTO>> GetEspecialidad(int id) =>
            await servicio.Obtener(id);

        // POST: api/especialidades
        [HttpPost]
        [Authorize(Roles = Roles.Admin)]
        public async Task<ActionResult<EspecialidadDTO>> PostEspecialidad(EspecialidadRequest request)
        {
            var creada = await servicio.Crear(request);
            return CreatedAtAction(nameof(GetEspecialidad), new { id = creada.IdEspecialidad }, creada);
        }

        // PUT: api/especialidades/1
        [HttpPut("{id:int}")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> PutEspecialidad(int id, EspecialidadRequest request)
        {
            await servicio.Actualizar(id, request);
            return NoContent();
        }

        // DELETE: api/especialidades/1
        [HttpDelete("{id:int}")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> DeleteEspecialidad(int id)
        {
            await servicio.Borrar(id);
            return NoContent();
        }
    }
}
