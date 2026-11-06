namespace DependencyInjectionLab.Services
{
    // Mỗi instance mang một Guid riêng → so Guid là biết hai chỗ inject có dùng chung instance hay không
    public interface IOperation
    {
        Guid OperationId { get; }
    }

    // 3 interface giống hệt nhau, chỉ để đăng ký 3 lifetime khác nhau cho cùng một class
    public interface ITransientOperation : IOperation { }

    public interface IScopedOperation : IOperation { }

    public interface ISingletonOperation : IOperation { }

    public class Operation : ITransientOperation, IScopedOperation, ISingletonOperation
    {
        public Guid OperationId { get; } = Guid.NewGuid();
    }
}
