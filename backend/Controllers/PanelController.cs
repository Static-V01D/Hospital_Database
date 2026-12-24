using HospitalAPI.Common;
using HospitalAPI.DTOs;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PanelController(PanelService servicio) : ControllerBase
    {
        // GET: api/panel/resumen?hoy=2026-11-15
        // "hoy" es la fecha local del navegador; si falta se usa la de la clínica.
        [HttpGet("resumen")]
        public async Task<ActionResult<PanelResumenDTO>> GetResumen([FromQuery, FechaRazonable] DateTime? hoy) =>
            await servicio.Resumen(hoy);
    }
}
