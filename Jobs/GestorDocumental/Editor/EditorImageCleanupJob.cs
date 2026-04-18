using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.Services.Service.GestorDocumental.Editor;

namespace MiApp.Services.Jobs.GestorDocumental.Editor
{
    public sealed class EditorImageCleanupJob
    {
        private readonly IServiceLimpiezaEditorImages _service;

        public EditorImageCleanupJob(IServiceLimpiezaEditorImages service)
        {
            _service = service;
        }

        public Task RunAsync(string defaultDbAlias, int olderThanMinutes, int limit)
        {
            var request = new LimpiezaEditorImagesRequestDto
            {
                DryRun = false,
                OlderThanMinutes = olderThanMinutes,
                Limit = limit
            };

            return _service.LimpiaImagenesHuerfanasAsync(request, defaultDbAlias);
        }
    }
}
