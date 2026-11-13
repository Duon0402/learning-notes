using AutoMapper;
using Microsoft.Extensions.Logging;

namespace MappingLab;

// Profile = nơi gom các CreateMap của một nhóm type (thường mỗi module / feature một profile)
public class EventProfile : Profile
{
    public EventProfile()
    {
        // TODO (buổi #43, bước 3): CreateMap<Event, EventCapacityDto>() — chạy thử, xem bước 1–2 và 3 in ra gì
        // TODO (buổi #43, bước 3b): sửa để AssertConfigurationIsValid qua: Capacity = tổng Quantity các hạng vé

        CreateMap<Event, EventSummaryDto>().ForMember(d => d.MinPrice, o => o.MapFrom(s => s.TicketTypes.Min(t => t.Price)));
        CreateMap<Event, EventCapacityDto>();
    }
}

public static class AutoMapperSetup
{
    // Từ AutoMapper 15, MapperConfiguration cần ILoggerFactory (dùng để ghi cảnh báo license).
    // Trong ASP.NET Core: services.AddAutoMapper(cfg => cfg.LicenseKey = "...", typeof(EventProfile))
    public static MapperConfiguration CreateConfiguration(ILoggerFactory loggerFactory)
    {
        return new MapperConfiguration(cfg => cfg.AddProfile<EventProfile>(), loggerFactory);
    }

    // Bước 4: để AutoMapper dịch mapping thành Expression → EF sinh SQL chỉ lấy cột cần
    public static List<EventSummaryDto> ListWithProjectTo(LabDbContext db, MapperConfiguration configuration)
    {
        // TODO (buổi #43, bước 4): return db.Events.ProjectTo<EventSummaryDto>(configuration).ToList();
        throw new NotImplementedException();
    }
}
