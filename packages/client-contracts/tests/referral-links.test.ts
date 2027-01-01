import { describe, expect, it } from 'vitest';
import { isMyReferralAttribution, isReferralBudgetDetail, isReferralLink, isReferralLinkPage, isReferralPreview, isReferralSourceReceipt,
  isReferralChannelSummary, isReferralObservationDetail, readReferralFragment } from '../src/promoters.js';

const code = '0123456789abcdef'.repeat(2);
const fragment = '#referralCode=' + code + '&product=education';
const link = { id: '019bc2b1-2a40-7cc3-8992-a80de51bf296', channelNo: 1, version: 1, status: 'Active',
  shareUrl: 'https://school.example/join' + fragment, expiresAtUtc: '2026-12-30T00:00:00Z' };

describe('推广链接契约', () => {
  it('仅接受有效状态下的 HTTPS 分享地址', () => {
    expect(isReferralLink(link)).toBe(true);
    expect(isReferralLink({ ...link, shareUrl: link.shareUrl.replace('https:', 'http:') })).toBe(false);
    expect(isReferralLink({ ...link, status: 'Revoked' })).toBe(false);
    expect(isReferralLink({ ...link, status: 'Revoked', shareUrl: null })).toBe(true);
    expect(isReferralLinkPage({ items: [link, link], requestId: null })).toBe(false);
  });

  it('拒绝把未绑定状态或推广码误当成已绑定回执或来源引用', () => {
    const opened = { status: 'Open', confirmedSources: 1, channelNo: null, boundAtUtc: null, bindingId: null, budgetStatus: 'NotOffered' };
    expect(isMyReferralAttribution(opened)).toBe(true);
    expect(isMyReferralAttribution({ ...opened, status: 'Attributed' })).toBe(false);
    expect(isMyReferralAttribution({ ...opened, status: 'WindowClosed' })).toBe(false);
    expect(isMyReferralAttribution({ ...opened, confirmedSources: 0, status: 'Attributed', channelNo: 2,
      boundAtUtc: '2026-12-30T00:00:00Z', bindingId: link.id, budgetStatus: 'Pending' })).toBe(true);
    expect(isMyReferralAttribution({ ...opened, budgetStatus: 'Reserved' })).toBe(false);
    expect(isReferralSourceReceipt({ reference: code, expiresAtUtc: '2026-12-30T00:00:00Z' })).toBe(false);
    expect(isReferralSourceReceipt({ reference: 'f'.repeat(40), expiresAtUtc: '2026-12-30T00:00:00Z' })).toBe(true);
  });

  it('接受原单预算状态与字符串积分，拒绝超额和未知状态', () => {
    const detail = { id: link.id, programId: link.id, campaignId: link.id, status: 'Reserved',
      inviterPoints: '100', recipientPoints: '30', holdUntilUtc: '2027-01-09T00:00:00Z' };
    expect(isReferralBudgetDetail(detail)).toBe(true);
    expect(isReferralBudgetDetail({ ...detail, recipientPoints: '31' })).toBe(false);
    expect(isReferralBudgetDetail({ ...detail, inviterPoints: 100 })).toBe(false);
    expect(isReferralBudgetDetail({ ...detail, status: 'NotOffered' })).toBe(false);
  });

  it('渠道汇总保留大整数，拒绝缺失和乱序渠道', () => {
    const items = Array.from({ length: 10 }, (_, i) => ({ channelNo: i + 1, captured: '9007199254740993',
      attributed: '1', requested: '1' }));
    const summary = { fromUtc: '2026-12-01T00:00:00Z', untilUtc: '2026-12-30T00:00:00Z', items };
    expect(isReferralChannelSummary(summary)).toBe(true);
    expect(isReferralChannelSummary({ ...summary, items: items.slice(1) })).toBe(false);
    expect(isReferralChannelSummary({ ...summary, items: items.slice().reverse() })).toBe(false);
    expect(isReferralChannelSummary({ ...summary, untilUtc: summary.fromUtc })).toBe(false);
    expect(isReferralChannelSummary({ ...summary, items: items.map(row => ({ ...row, captured: 12 })) })).toBe(false);
  });

  it('核验结果校验时间、里程碑范围和双边候选分', () => {
    const detail = { bindingId: link.id, status: 'Qualified', fromUtc: '2026-12-30T00:00:00Z',
      observeUntilUtc: '2027-01-06T00:00:00Z', graceUntilUtc: '2027-01-09T00:00:00Z',
      verifiedAtUtc: '2027-01-09T00:00:01Z', milestones: ['ContactVerified', 'CoreTask', 'ActiveDay'],
      activeDays: 3, inviterCandidatePoints: '70', recipientCandidatePoints: '30', reviewStatus: null, installments: null, settlement: null };
    const settlement = { inviterIssued: '70', recipientIssued: '30', inviterReleased: '30', recipientReleased: '0',
      settledAtUtc: '2027-01-09T00:00:02Z' };
    expect(isReferralObservationDetail({ ...detail, settlement })).toBe(true);
    const released = { ...settlement, inviterIssued: '0', recipientIssued: '0', inviterReleased: '100', recipientReleased: '30' };
    expect(isReferralObservationDetail({ ...detail, reviewStatus: 'Rejected', settlement: released })).toBe(true);
    expect(isReferralObservationDetail({ ...detail, reviewStatus: 'Rejected', installments: { inviterIssued: '70', recipientIssued: '30' },
      settlement })).toBe(true);
    expect(isReferralObservationDetail({ ...detail, reviewStatus: 'Pending', settlement })).toBe(false);
    expect(isReferralObservationDetail({ ...detail, settlement: { ...settlement, inviterReleased: '31' } })).toBe(false);
    expect(isReferralObservationDetail({ ...detail, settlement: { ...settlement, recipientIssued: '29' } })).toBe(false);
    expect(isReferralObservationDetail({ ...detail, status: 'Grace', verifiedAtUtc: null, settlement })).toBe(false);
    expect(isReferralObservationDetail(detail)).toBe(true);
    expect(isReferralObservationDetail({ ...detail, status: 'Grace', verifiedAtUtc: null })).toBe(true);
    expect(isReferralObservationDetail({ ...detail, status: 'Grace' })).toBe(false);
    expect(isReferralObservationDetail({ ...detail, verifiedAtUtc: detail.observeUntilUtc })).toBe(false);
    expect(isReferralObservationDetail({ ...detail, recipientCandidatePoints: '150' })).toBe(false);
    expect(isReferralObservationDetail({ ...detail, milestones: ['DeviceFingerprint'] })).toBe(false);
  });

  it('只读取固定的推广片段，忽略重复参数和伪造渠道', () => {
    expect(readReferralFragment(fragment)).toEqual({ code, productCode: 'education' });
    expect(readReferralFragment(fragment + '&product=other')).toBeNull();
    expect(readReferralFragment(fragment + '&channelNo=10')).toBeNull();
    expect(readReferralFragment(fragment.replace(code, code.slice(1)))).toBeNull();
    expect(isReferralPreview({ channelNo: 10 })).toBe(true);
    expect(isReferralPreview({ channelNo: 11 })).toBe(false);
  });
});
