import React, { useState } from 'react';
import { 
  Lock, 
  UserCheck, 
  Eye, 
  EyeOff, 
  AlertCircle, 
  RefreshCw, 
  Globe, 
  ShieldCheck 
} from 'lucide-react';
import { login } from '../../services/api';
import type { UserProfile } from '../../types/api';

interface LoginPageProps {
  lang: 'ar' | 'en';
  onToggleLanguage: () => void;
  onLoginSuccess: (user: UserProfile) => void;
}

export const LoginPage: React.FC<LoginPageProps> = ({
  lang,
  onToggleLanguage,
  onLoginSuccess
}) => {
  const isRtl = lang === 'ar';

  const [employeeNumber, setEmployeeNumber] = useState<string>('');
  const [password, setPassword] = useState<string>('');
  const [showPassword, setShowPassword] = useState<boolean>(false);
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const cleanEmp = employeeNumber.trim();

    if (!cleanEmp || !password) {
      setError(
        isRtl 
          ? 'يرجى إدخال الرقم الوظيفي وكلمة المرور.' 
          : 'Please enter both Employee Number and Password.'
      );
      return;
    }

    // Temporary 4-6 digit employee number compatibility validation (GOV-DEC-EMP-FORMAT)
    // Whitespace Policy (Option B): cleanEmp has boundary whitespace trimmed; internal whitespace fails regex
    if (!/^\d{4,6}$/.test(cleanEmp)) {
      setError(
        isRtl 
          ? 'الرقم الوظيفي يجب أن يتكون من 4 إلى 6 أرقام (مثال: 4108 أو 41082).' 
          : 'Employee number must be 4 to 6 digits (e.g. 4108 or 41082).'
      );
      return;
    }

    setSubmitting(true);
    setError(null);

    try {
      const response = await login(cleanEmp, password);
      onLoginSuccess(response.user);
    } catch (err: unknown) {
      const message = err instanceof Error 
        ? err.message 
        : (isRtl ? 'فشل تسجيل الدخول. يرجى التحقق من صحة البيانات.' : 'Authentication failed. Please verify your credentials.');
      setError(message);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div 
      className={`min-h-screen bg-zu-canvas flex flex-col justify-between ${isRtl ? 'font-arabic' : 'font-sans'}`}
      dir={isRtl ? 'rtl' : 'ltr'}
    >
      {/* Top Bar with Language Toggle & University Brand Header */}
      <header className="w-full max-w-7xl mx-auto px-6 py-4 flex items-center justify-between">
        <div className="flex items-center gap-3">
          <div className="w-10 h-10 rounded-xl bg-zu-primary flex items-center justify-center text-white font-extrabold text-lg shadow-sm">
            ZU
          </div>
          <div>
            <span className="text-xs font-bold text-zu-primary uppercase tracking-wider block">
              {isRtl ? 'جامعة الزرقاء' : 'Zarqa University'}
            </span>
            <span className="text-xs text-zu-text-muted block">
              {isRtl ? 'عمادة التطوير الأكاديمي وضمان الجودة' : 'Deanship of Academic Development & Quality Assurance'}
            </span>
          </div>
        </div>

        <button
          onClick={onToggleLanguage}
          type="button"
          className="flex items-center gap-2 px-3 py-1.5 rounded-lg border border-zu-border bg-white text-xs font-semibold text-zu-text hover:bg-zu-subtle transition-colors shadow-xs"
          title={isRtl ? 'Switch to English' : 'التحويل إلى العربية'}
        >
          <Globe className="w-4 h-4 text-zu-text-muted" />
          <span>{isRtl ? 'English' : 'العربية'}</span>
        </button>
      </header>

      {/* Main Login Card Container */}
      <main className="flex-1 flex items-center justify-center px-4 py-8">
        <div className="w-full max-w-md">
          {/* Main Card */}
          <div className="bg-white rounded-2xl border border-zu-border shadow-md overflow-hidden">
            {/* University Crest & Card Header */}
            <div className="bg-gradient-to-b from-blue-50/60 to-transparent p-6 pb-4 border-b border-zu-border/60 text-center">
              <div className="mx-auto w-14 h-14 rounded-2xl bg-zu-primary/10 border border-zu-primary/20 flex items-center justify-center text-zu-primary mb-3 shadow-inner">
                <ShieldCheck className="w-8 h-8 text-zu-primary" />
              </div>
              <h1 className="text-xl font-bold text-zu-text">
                {isRtl ? 'تسجيل الدخول المؤسسي' : 'Employee Portal Sign In'}
              </h1>
              <p className="text-xs text-zu-text-muted mt-1">
                {isRtl 
                  ? 'نظام إدارة الجودة والاعتماد الأكاديمي (ZU-ISO)' 
                  : 'Institutional Quality & Accreditation System (ZU-ISO)'}
              </p>
            </div>

            {/* Error Notification Alert */}
            {error && (
              <div className="m-6 mb-0 p-3.5 rounded-xl bg-red-50 border border-red-200 text-xs text-red-800 flex items-start gap-2.5 animate-in fade-in duration-200">
                <AlertCircle className="w-4 h-4 text-status-danger shrink-0 mt-0.5" />
                <div className="flex-1">
                  <p className="font-bold">{isRtl ? 'تعذر تسجيل الدخول' : 'Sign In Failed'}</p>
                  <p className="mt-0.5 text-[11px] text-red-700">{error}</p>
                </div>
              </div>
            )}

            {/* Form */}
            <form onSubmit={handleSubmit} className="p-6 space-y-4">
              {/* Employee Number Field */}
              <div>
                <label 
                  htmlFor="employeeNumber" 
                  className="block text-xs font-bold text-zu-text mb-1.5"
                >
                  {isRtl ? 'الرقم الوظيفي (4 إلى 6 أرقام)' : 'Employee Number (4 to 6 Digits)'}
                  <span className="text-status-danger ms-1">*</span>
                </label>
                <div className="relative">
                  <div className="absolute inset-y-0 start-0 flex items-center ps-3 pointer-events-none text-zu-text-muted">
                    <UserCheck className="w-4 h-4" />
                  </div>
                  <input
                    id="employeeNumber"
                    name="employeeNumber"
                    type="text"
                    inputMode="numeric"
                    maxLength={12}
                    dir="ltr"
                    autoComplete="username"
                    required
                    value={employeeNumber}
                    onChange={(e) => {
                      setEmployeeNumber(e.target.value);
                    }}
                    placeholder={isRtl ? 'مثال: 4108 أو 41082' : 'e.g. 4108 or 41082'}
                    className="w-full ps-9 pe-3 py-2.5 rounded-xl border border-zu-border bg-white text-xs text-zu-text focus:outline-hidden focus:ring-2 focus:ring-zu-primary/20 focus:border-zu-primary transition-all font-mono tracking-wider"
                  />
                </div>
              </div>

              {/* Password Field with Show/Hide Toggle */}
              <div>
                <label 
                  htmlFor="password" 
                  className="block text-xs font-bold text-zu-text mb-1.5"
                >
                  {isRtl ? 'كلمة المرور' : 'Password'}
                  <span className="text-status-danger ms-1">*</span>
                </label>
                <div className="relative">
                  <div className="absolute inset-y-0 start-0 flex items-center ps-3 pointer-events-none text-zu-text-muted">
                    <Lock className="w-4 h-4" />
                  </div>
                  <input
                    id="password"
                    name="password"
                    type={showPassword ? 'text' : 'password'}
                    dir="ltr"
                    autoComplete="current-password"
                    required
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    placeholder="••••••••••••"
                    className="w-full ps-9 pe-10 py-2.5 rounded-xl border border-zu-border bg-white text-xs text-zu-text focus:outline-hidden focus:ring-2 focus:ring-zu-primary/20 focus:border-zu-primary transition-all font-mono"
                  />
                  <button
                    type="button"
                    onClick={() => setShowPassword(!showPassword)}
                    tabIndex={-1}
                    aria-label={showPassword ? 'Hide password' : 'Show password'}
                    className="absolute inset-y-0 end-0 flex items-center pe-3 text-zu-text-muted hover:text-zu-text transition-colors"
                  >
                    {showPassword ? (
                      <EyeOff className="w-4 h-4" />
                    ) : (
                      <Eye className="w-4 h-4" />
                    )}
                  </button>
                </div>
              </div>

              {/* Submit Button */}
              <div className="pt-2">
                <button
                  type="submit"
                  disabled={submitting}
                  className="w-full py-2.5 px-4 rounded-xl bg-zu-primary hover:bg-zu-primary-dark text-white text-xs font-bold shadow-xs hover:shadow transition-all flex items-center justify-center gap-2 disabled:opacity-60 disabled:cursor-not-allowed"
                >
                  {submitting ? (
                    <>
                      <RefreshCw className="w-4 h-4 animate-spin" />
                      <span>{isRtl ? 'جاري التحقق...' : 'Authenticating...'}</span>
                    </>
                  ) : (
                    <span>{isRtl ? 'تسجيل الدخول' : 'Sign In'}</span>
                  )}
                </button>
              </div>
            </form>
          </div>

          {/* Privacy & System Protection Notice */}
          <div className="mt-4 text-center text-[11px] text-zu-text-muted space-y-1">
            <p>
              {isRtl 
                ? 'نظام داخلي محمي بموجب سياسات أمن المعلومات بجامعة الزرقاء.' 
                : 'Protected internal system under Zarqa University security policies.'}
            </p>
          </div>
        </div>
      </main>

      {/* University Standard Footer */}
      <footer className="w-full py-4 px-6 text-center text-xs text-zu-text-muted border-t border-zu-border/80 bg-white/50">
        <p>
          {isRtl 
            ? 'جامعة الزرقاء — عمادة التطوير الأكاديمي وضمان الجودة © 2026' 
            : 'Zarqa University — Deanship of Academic Development & Quality Assurance © 2026'}
        </p>
      </footer>
    </div>
  );
};
