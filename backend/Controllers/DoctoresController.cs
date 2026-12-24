using HospitalAPI.Common;
using HospitalAPI.DTOs;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class DoctoresController(DoctorService servicio) : ControllerBase
    {
        // GET: api/doctores?idEspecialidad=2&pagina=1&tamano=50
        [HttpGet]
        public async Task<ActionResult<IEnumerable<DoctorDTO>>> GetDoctores([FromQuery] int? idEspecialidad, [FromQuery] PaginacionQuery paginacion) =>
            this.Lista(await servicio.Listar(idEspecialidad, paginacion));

        // GET: api/doctores/1
        [HttpGet("{id:int}")]
        public async Task<ActionResult<DoctorDTO>> GetDoctor(int id) =>
            await servicio.Obtener(id);

        // POST: api/doctores
        [HttpPost]
        [Authorize(Roles = Roles.Admin)]
        public async Task<ActionResult<DoctorDTO>> PostDoctor(DoctorRequest request)
        {
            var creado = await servicio.Crear(request);
            return CreatedAtAction(nameof(GetDoctor), new { id = creado.IdDoctor }, creado);
        }

        // PUT: api/doctores/1
        [HttpPut("{id:int}")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> PutDoctor(int id, DoctorRequest request)
        {
            await servicio.Actualizar(id, request);
            return NoContent();
        }

        // DELETE: api/doctores/1
        [HttpDelete("{id:int}")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> DeleteDoctor(int id)
        {
            await servicio.Borrar(id);
            return NoContent();
        }
    }
}
