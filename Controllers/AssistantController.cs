using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetClinic.Services;

namespace VetClinic.Controllers;

[Authorize]
public class AssistantController(IAssistantService assistant) : Controller
{
    public async Task<IActionResult> Index()
    {
        ViewBag.Status = await assistant.GetStatusAsync();
        return View();
    }

    [HttpGet("/api/assistant/status")]
    public async Task<ActionResult<AssistantStatusDto>> Status(CancellationToken ct)
        => Ok(await assistant.GetStatusAsync(ct));

    public record ChatRequest(string Message, string? Model, List<ChatMessageInput>? History);

    [HttpPost("/api/assistant/chat")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<AssistantReplyDto>> Chat([FromBody] ChatRequest req, CancellationToken ct)
    {
        var userId = User.ToContext().UserId;
        var res = await assistant.ChatAsync(userId, req.Message, req.Model, req.History, ct);
        return res.Success ? Ok(res) : BadRequest(res);
    }
}
