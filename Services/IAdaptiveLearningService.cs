using AdaptiveLearningSystem.Services.Dtos;

namespace AdaptiveLearningSystem.Services
{
    public interface IAdaptiveLearningService
    {
        Task<AdaptiveLearningAnalysis> AnalyzeStudentAsync(int studentId, CancellationToken cancellationToken = default);
    }
}
