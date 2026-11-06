namespace DependencyInjectionLab.Services
{
    // Nơi inject thứ hai trong cùng một request — để so với Guid mà endpoint nhận trực tiếp
    public class OperationReporter
    {
        public OperationReporter(
            ITransientOperation transient,
            IScopedOperation scoped,
            ISingletonOperation singleton)
        {
            Transient = transient;
            Scoped = scoped;
            Singleton = singleton;
        }

        public ITransientOperation Transient { get; }
        public IScopedOperation Scoped { get; }
        public ISingletonOperation Singleton { get; }
    }
}
