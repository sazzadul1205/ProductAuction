using System.ComponentModel.DataAnnotations;

namespace ProductAuction.API.DTOs.Dispute
{
    public class CreateDisputeMessageDto
    {
        [StringLength(2000)]
        public string? Body { get; set; }

        public IFormFile? Attachment { get; set; }
    }
}