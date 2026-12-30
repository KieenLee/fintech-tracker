import { useState } from "react";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Loader2, Wallet } from "lucide-react";
import { useToast } from "@/components/ui/use-toast";
import { accountService } from "@/services/accountService";

interface AddAccountDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onAccountCreated: () => void;
}

export const AddAccountDialog: React.FC<AddAccountDialogProps> = ({
  open,
  onOpenChange,
  onAccountCreated,
}) => {
  const { toast } = useToast();
  const [submitting, setSubmitting] = useState(false);
  const [accountName, setAccountName] = useState("");
  const [accountType, setAccountType] = useState<
    "cash" | "bank_account" | "e_wallet" | "credit_card"
  >("cash");
  const [currentBalance, setCurrentBalance] = useState("0");
  const [currencyCode, setCurrencyCode] = useState("VND");

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!accountName.trim()) {
      toast({
        title: "Thiếu tên ví",
        description: "Vui lòng nhập tên ví (VD: Tiền mặt, Momo, Vietcombank).",
        variant: "destructive",
      });
      return;
    }

    try {
      setSubmitting(true);
      await accountService.createAccount({
        accountName: accountName.trim(),
        accountType,
        currentBalance: Number(currentBalance) || 0,
        currencyCode,
      });

      toast({
        title: "Đã tạo ví mới",
        description: `Ví "${accountName.trim()}" đã sẵn sàng sử dụng.`,
      });

      setAccountName("");
      setCurrentBalance("0");
      setAccountType("cash");
      onOpenChange(false);
      onAccountCreated();
    } catch (error: any) {
      toast({
        title: "Không thể tạo ví",
        description: error.response?.data?.message || "Vui lòng thử lại.",
        variant: "destructive",
      });
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-[420px]">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <Wallet className="h-5 w-5" />
            Thêm ví / tài khoản mới
          </DialogTitle>
          <DialogDescription>
            Tạo ví để phân loại nguồn tiền. Bạn cũng có thể chat nhanh{" "}
            <span className="font-medium">"Tạo ví Momo 500k"</span> trong Thêm
            nhanh hoặc Telegram.
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-2">
            <Label htmlFor="accountName">Tên ví</Label>
            <Input
              id="accountName"
              placeholder="VD: Tiền mặt, Momo, Vietcombank..."
              value={accountName}
              onChange={(e) => setAccountName(e.target.value)}
            />
          </div>

          <div className="space-y-2">
            <Label>Loại ví</Label>
            <Select
              value={accountType}
              onValueChange={(val) =>
                setAccountType(
                  val as "cash" | "bank_account" | "e_wallet" | "credit_card"
                )
              }
            >
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="cash">Tiền mặt</SelectItem>
                <SelectItem value="bank_account">Ngân hàng</SelectItem>
                <SelectItem value="e_wallet">Ví điện tử</SelectItem>
                <SelectItem value="credit_card">Thẻ tín dụng</SelectItem>
              </SelectContent>
            </Select>
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div className="space-y-2">
              <Label htmlFor="currentBalance">Số dư ban đầu</Label>
              <Input
                id="currentBalance"
                type="number"
                value={currentBalance}
                onChange={(e) => setCurrentBalance(e.target.value)}
              />
            </div>

            <div className="space-y-2">
              <Label>Tiền tệ</Label>
              <Select value={currencyCode} onValueChange={setCurrencyCode}>
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="VND">VND</SelectItem>
                  <SelectItem value="USD">USD</SelectItem>
                  <SelectItem value="EUR">EUR</SelectItem>
                </SelectContent>
              </Select>
            </div>
          </div>

          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
            >
              Hủy
            </Button>
            <Button type="submit" disabled={submitting}>
              {submitting && <Loader2 className="h-4 w-4 mr-2 animate-spin" />}
              Tạo ví
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
};
