using HospitalAPI.Common;
using HospitalAPI.DTOs;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = Roles.AdminOMedico)]
    public class ConsultasController(ConsultaService servicio) : ControllerBase
    {
        // GET: api/consultas?pagina=1&tamano=50
        [HttpGet]
        public async Task<ActionResult<IEnumerable<ConsultaDTO>>> GetConsultas([FromQuery] PaginacionQuery paginacion) =>
            this.Lista(await servicio.Listar(paginacion));

        // GET: api/consultas/1
        [HttpGet("{id:int}")]
        public async Task<ActionResult<ConsultaDTO>> GetConsulta(int id) =>
            await servicio.Obtener(id);

        // POST: api/consultas
        [HttpPost]
        public async Task<ActionResult<ConsultaDTO>> PostConsulta(ConsultaRequest request)
        {
            var creada = await servicio.Crear(request);
            return CreatedAtAction(nameof(GetConsulta), new { id = creada.IdConsulta }, creada);
        }

        // PUT: api/consultas/1
        [HttpPut("{id:int}")]
        public async Task<IActionResult> PutConsulta(int id, ConsultaRequest request)
        {
            await servicio.Actualizar(id, request);
            return NoContent();
        }

        // DELETE: api/consultas/1
        [HttpDelete("{id:int}")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> DeleteConsulta(int id)
        {
            await servicio.Borrar(id);
            return NoContent();
        }
    }
}
