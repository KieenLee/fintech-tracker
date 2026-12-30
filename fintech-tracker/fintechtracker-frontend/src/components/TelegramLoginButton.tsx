import { useEffect, useRef, useState } from "react";
import { Button } from "@/components/ui/button";
import { useToast } from "@/hooks/use-toast";
import { ExternalLink, Loader2, Send } from "lucide-react";
import { settingsService } from "@/services/settingsService";

interface TelegramLoginButtonProps {
  botUsername: string;
  onSuccess: () => void;
}

export const TelegramLoginButton: React.FC<TelegramLoginButtonProps> = ({
  onSuccess,
}) => {
  const { toast } = useToast();
  const [loading, setLoading] = useState(false);
  const [waiting, setWaiting] = useState(false);
  const [linkUrl, setLinkUrl] = useState<string | null>(null);
  const pollRef = useRef<number | null>(null);
  const timeoutRef = useRef<number | null>(null);

  const stopPolling = () => {
    if (pollRef.current !== null) {
      window.clearInterval(pollRef.current);
      pollRef.current = null;
    }
    if (timeoutRef.current !== null) {
      window.clearTimeout(timeoutRef.current);
      timeoutRef.current = null;
    }
  };

  useEffect(() => {
    return () => stopPolling();
  }, []);

  const handleStartLink = async () => {
    try {
      setLoading(true);
      stopPolling();

      const data = await settingsService.createTelegramLinkToken();
      setLinkUrl(data.linkUrl);
      setWaiting(true);

      // Mở thẳng app Telegram / t.me deep link
      window.open(data.linkUrl, "_blank", "noopener,noreferrer");

      // Poll trạng thái liên kết mỗi 3 giây
      pollRef.current = window.setInterval(async () => {
        try {
          const status = await settingsService.getTelegramLink();
          if (status.isLinked) {
            stopPolling();
            setWaiting(false);
            toast({
              title: "✅ Liên kết thành công!",
              description: "Tài khoản Telegram đã được liên kết với hệ thống.",
            });
            onSuccess();
          }
        } catch {
          // Bỏ qua lỗi mạng tạm thời trong lúc poll
        }
      }, 3000);

      // Hết hạn sau 5 phút
      timeoutRef.current = window.setTimeout(() => {
        stopPolling();
        setWaiting(false);
        setLinkUrl(null);
      }, (data.expiresInSeconds || 300) * 1000);
    } catch (error: any) {
      console.error("Failed to create Telegram link token:", error);
      toast({
        title: "❌ Không tạo được mã liên kết",
        description:
          error.response?.data?.message ||
          "Vui lòng thử lại sau.",
        variant: "destructive",
      });
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="flex flex-col items-center gap-3 py-2">
      {!waiting ? (
        <Button
          type="button"
          onClick={handleStartLink}
          disabled={loading}
          className="bg-[#229ED9] hover:bg-[#1d8bbf] text-white px-6 py-2 h-11 rounded-lg font-medium"
        >
          {loading ? (
            <Loader2 className="h-4 w-4 mr-2 animate-spin" />
          ) : (
            <Send className="h-4 w-4 mr-2" />
          )}
          Mở Telegram để liên kết
        </Button>
      ) : (
        <div className="flex flex-col items-center gap-2 text-center">
          <div className="flex items-center gap-2 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin text-[#229ED9]" />
            <span>
              Đang chờ bạn bấm <strong>Start</strong> trên Telegram...
            </span>
          </div>
          {linkUrl && (
            <div className="flex items-center gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                asChild
              >
                <a href={linkUrl} target="_blank" rel="noopener noreferrer">
                  <ExternalLink className="h-3.5 w-3.5 mr-1.5" />
                  Mở lại Telegram
                </a>
              </Button>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={() => {
                  stopPolling();
                  setWaiting(false);
                  setLinkUrl(null);
                }}
              >
                Hủy
              </Button>
            </div>
          )}
        </div>
      )}
    </div>
  );
};
