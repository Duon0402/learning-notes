using Mapster;

namespace MappingLab;

public static class MapsterSetup
{
    // Mapster chạy được KHÔNG cần cấu hình (ev.Adapt<EventSummaryDto>()) — cấu hình chỉ cho phần không tự đoán được
    public static TypeAdapterConfig CreateConfig()
    {
        // TODO (buổi #43, bước 6): tạo new TypeAdapterConfig();
        //   bật RequireDestinationMemberSource = true (field đích không có nguồn → lỗi khi Compile, giống AssertConfigurationIsValid)
        //   NewConfig<Event, EventSummaryDto>().Map(d => d.MinPrice, s => s.TicketTypes.Min(t => t.Price));
        //   gọi config.Compile() để kiểm tra ngay lúc khởi động, rồi return config
        throw new NotImplementedException();
    }

    public static List<EventSummaryDto> ListWithProjectToType(LabDbContext db, TypeAdapterConfig config)
    {
        // TODO (buổi #43, bước 6): return db.Events.ProjectToType<EventSummaryDto>(config).ToList();
        throw new NotImplementedException();
    }
}
