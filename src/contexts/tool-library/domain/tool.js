/** Tool aggregate. Pure domain: no browser, storage, or UI dependencies. */
export class Tool {
  constructor(data) {
    if (!data.id || !data.name?.trim()) throw new Error('工具 ID 和名称不能为空');
    if (!['standard', 'enhanced'].includes(data.mode)) throw new Error('不支持的接入模式');
    if (!data.location?.trim()) throw new Error('请填写工具位置');
    Object.assign(this, { description:'', category:'开发工具', icon:'box', color:'slate', favorite:false, version:'1.0.0', source:'external', parameters:[], ...data });
  }
  toggleFavorite() { return new Tool({ ...this, favorite:!this.favorite }); }
}
