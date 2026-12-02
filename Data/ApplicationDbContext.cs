using AdaptiveLearningSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace AdaptiveLearningSystem.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<UserProfile> Users => Set<UserProfile>();
        public DbSet<PdfDocument> PdfDocuments => Set<PdfDocument>();
        public DbSet<Quiz> Quizzes => Set<Quiz>();
        public DbSet<Question> Questions => Set<Question>();
        public DbSet<AnswerOption> AnswerOptions => Set<AnswerOption>();
        public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
        public DbSet<StudentAnswer> StudentAnswers => Set<StudentAnswer>();
        public DbSet<Result> Results => Set<Result>();
        public DbSet<Role> Roles => Set<Role>();
        public DbSet<Topic> Topics => Set<Topic>();
        public DbSet<VideoLesson> VideoLessons => Set<VideoLesson>();
        public DbSet<UserProgress> UserProgressRecords => Set<UserProgress>();
        public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
        public DbSet<UserNotification> UserNotifications => Set<UserNotification>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<UserProfile>()
                .HasIndex(user => user.Email)
                .IsUnique();

            modelBuilder.Entity<Role>()
                .HasIndex(role => role.Name)
                .IsUnique();

            modelBuilder.Entity<Topic>()
                .HasIndex(topic => topic.Name)
                .IsUnique();

            modelBuilder.Entity<VideoLesson>()
                .HasIndex(video => new { video.TopicId, video.IsPublished });

            modelBuilder.Entity<VideoLesson>()
                .HasIndex(video => video.PdfDocumentId);

            modelBuilder.Entity<UserProgress>()
                .HasIndex(progress => new { progress.UserId, progress.TopicId, progress.VideoLessonId });

            modelBuilder.Entity<ActivityLog>()
                .HasIndex(log => log.CreatedAt);

            modelBuilder.Entity<UserNotification>()
                .HasIndex(notification => new
                {
                    notification.UserId,
                    notification.IsRead,
                    notification.CreatedAt
                });

            modelBuilder.Entity<PdfDocument>()
                .HasIndex(pdf => pdf.UploadedAt);

            modelBuilder.Entity<PdfDocument>()
                .HasIndex(pdf => pdf.Course);

            modelBuilder.Entity<Quiz>()
                .HasIndex(quiz => quiz.CreatedAt);

            modelBuilder.Entity<QuizAttempt>()
                .HasIndex(attempt => attempt.StudentId);

            modelBuilder.Entity<QuizAttempt>()
                .HasIndex(attempt => attempt.SubmittedAt);

            modelBuilder.Entity<QuizAttempt>()
                .HasIndex(attempt => new { attempt.StudentId, attempt.QuizId, attempt.SubmittedAt });

            modelBuilder.Entity<StudentAnswer>()
                .HasIndex(answer => new { answer.QuizAttemptId, answer.QuestionId })
                .IsUnique();

            if (Database.IsSqlServer())
            {
                modelBuilder.Entity<PdfDocument>()
                    .Property(pdf => pdf.FileData)
                    .HasColumnType("varbinary(max)");
            }

            modelBuilder.Entity<PdfDocument>()
                .HasOne(pdf => pdf.UploadedBy)
                .WithMany(user => user.UploadedPdfs)
                .HasForeignKey(pdf => pdf.UploadedById)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserProfile>()
                .HasOne(user => user.RoleEntity)
                .WithMany(role => role.Users)
                .HasForeignKey(user => user.RoleId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Quiz>()
                .HasOne(quiz => quiz.PdfDocument)
                .WithMany(pdf => pdf.Quizzes)
                .HasForeignKey(quiz => quiz.PdfDocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Question>()
                .HasOne(question => question.Quiz)
                .WithMany(quiz => quiz.Questions)
                .HasForeignKey(question => question.QuizId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Question>()
                .HasOne(question => question.TopicEntity)
                .WithMany(topic => topic.Questions)
                .HasForeignKey(question => question.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AnswerOption>()
                .HasOne(option => option.Question)
                .WithMany(question => question.AnswerOptions)
                .HasForeignKey(option => option.QuestionId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<QuizAttempt>()
                .HasOne(attempt => attempt.Student)
                .WithMany(user => user.QuizAttempts)
                .HasForeignKey(attempt => attempt.StudentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<QuizAttempt>()
                .HasIndex(attempt => attempt.SubmissionToken)
                .IsUnique()
                .HasDatabaseName("UX_QuizAttempt_SubmissionToken")
                .HasFilter("[SubmissionToken] IS NOT NULL");

            modelBuilder.Entity<QuizAttempt>()
                .HasOne(attempt => attempt.Quiz)
                .WithMany(quiz => quiz.Attempts)
                .HasForeignKey(attempt => attempt.QuizId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<StudentAnswer>()
                .HasOne(answer => answer.Attempt)
                .WithMany(attempt => attempt.StudentAnswers)
                .HasForeignKey(answer => answer.QuizAttemptId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<StudentAnswer>()
                .HasOne(answer => answer.Question)
                .WithMany()
                .HasForeignKey(answer => answer.QuestionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<StudentAnswer>()
                .HasOne(answer => answer.SelectedAnswerOption)
                .WithMany()
                .HasForeignKey(answer => answer.SelectedAnswerOptionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<QuizAttempt>()
                .Property(attempt => attempt.Score)
                .HasPrecision(8, 2);

            modelBuilder.Entity<QuizAttempt>()
                .Property(attempt => attempt.Percentage)
                .HasPrecision(5, 2);

            modelBuilder.Entity<StudentAnswer>()
                .Property(answer => answer.MarksAwarded)
                .HasPrecision(8, 2);

            modelBuilder.Entity<Result>()
                .Property(result => result.AverageScore)
                .HasPrecision(5, 2);

            modelBuilder.Entity<UserProgress>()
                .Property(progress => progress.CompletionPercentage)
                .HasPrecision(5, 2);

            modelBuilder.Entity<VideoLesson>()
                .HasOne(video => video.Topic)
                .WithMany(topic => topic.VideoLessons)
                .HasForeignKey(video => video.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<VideoLesson>()
                .HasOne(video => video.CreatedBy)
                .WithMany(user => user.CreatedVideoLessons)
                .HasForeignKey(video => video.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<VideoLesson>()
                .HasOne(video => video.PdfDocument)
                .WithMany(pdf => pdf.VideoLessons)
                .HasForeignKey(video => video.PdfDocumentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserProgress>()
                .HasOne(progress => progress.User)
                .WithMany(user => user.ProgressRecords)
                .HasForeignKey(progress => progress.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserProgress>()
                .HasOne(progress => progress.Topic)
                .WithMany(topic => topic.UserProgressRecords)
                .HasForeignKey(progress => progress.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserProgress>()
                .HasOne(progress => progress.VideoLesson)
                .WithMany(video => video.UserProgressRecords)
                .HasForeignKey(progress => progress.VideoLessonId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ActivityLog>()
                .HasOne(log => log.User)
                .WithMany(user => user.ActivityLogs)
                .HasForeignKey(log => log.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserNotification>()
                .HasOne(notification => notification.User)
                .WithMany(user => user.Notifications)
                .HasForeignKey(notification => notification.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Result>()
                .HasOne(result => result.QuizAttempt)
                .WithOne(attempt => attempt.Result)
                .HasForeignKey<Result>(result => result.QuizAttemptId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
